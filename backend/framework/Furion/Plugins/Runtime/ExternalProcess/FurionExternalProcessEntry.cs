// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using System.IO.Pipelines;
using System.Threading.Channels;

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程型插件运行条目，保存运行状态
/// </summary>
/// <remarks>
/// 停止与释放可以并发进入，进程与句柄只释放一次。
/// </remarks>
/// <param name="pluginId">插件标识</param>
/// <param name="process">子进程</param>
/// <param name="port">主回环端口</param>
/// <param name="logger">日志记录器</param>
/// <param name="loggerFactory">日志记录器工厂</param>
/// <param name="timeProvider">时间提供器</param>
/// <param name="channelToken">宿主到子进程的通道令牌</param>
/// <param name="mountAt">插件挂载槽位，默认 <see cref="FurionPluginMountSlot.Plugin" /></param>
/// <param name="publicBasePath">插件公开路径前缀，默认空表示根挂载</param>
/// <param name="declaration">激活时使用的进程声明，默认空时跳过停止钩子</param>
internal sealed class FurionExternalProcessEntry(string pluginId, Process process, int port, ILogger logger, ILoggerFactory loggerFactory, TimeProvider timeProvider, string channelToken, FurionPluginMountSlot mountAt = FurionPluginMountSlot.Plugin, string publicBasePath = "", FurionPluginProcess? declaration = null) : IDisposable
{
    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; } = pluginId;

    /// <summary>
    /// 子进程
    /// </summary>
    public Process Process { get; } = process;

    /// <summary>
    /// 主回环端口
    /// </summary>
    public int Port { get; } = port;

    /// <summary>
    /// 宿主与子进程之间的通道令牌
    /// </summary>
    /// <remarks>
    /// 每次激活随机生成。
    /// </remarks>
    public string ChannelToken { get; } = channelToken;

    /// <summary>
    /// 插件挂载槽位
    /// </summary>
    public FurionPluginMountSlot MountAt { get; } = mountAt;

    /// <summary>
    /// 插件公开路径前缀
    /// </summary>
    /// <remarks>
    /// 根挂载与不保留完整路径的插件挂载为空。
    /// 健康、停止与事件桥路径都相对这个前缀拼接。
    /// </remarks>
    public string PublicBasePath { get; } = publicBasePath;

    /// <summary>
    /// 是否正在停止
    /// </summary>
    /// <remarks>
    /// 停止期间为真，意外退出不再回调。
    /// </remarks>
    public bool Stopping => Volatile.Read(ref _stopping);

    /// <summary>
    /// 是否正在停止的存储字段
    /// </summary>
    private bool _stopping;

    /// <summary>
    /// 是否已完成激活提交
    /// </summary>
    /// <remarks>
    /// 提交前退出的进程由激活路径终止与释放。
    /// </remarks>
    public bool Committed => Volatile.Read(ref _committed);

    /// <summary>
    /// 是否已完成激活提交的存储字段
    /// </summary>
    private bool _committed;

    /// <summary>
    /// 标记激活已提交
    /// </summary>
    public void MarkCommitted() => Volatile.Write(ref _committed, true);

    /// <summary>
    /// 事件桥订阅句柄
    /// </summary>
    /// <remarks>
    /// 激活时挂载，停止时释放，未启用时为空。
    /// </remarks>
    public IDisposable? EventBridge { get; set; }

    /// <summary>
    /// 子进程输出日志转发器
    /// </summary>
    private readonly FurionExternalProcessLogForwarder _logs = new(pluginId, loggerFactory, timeProvider);

    /// <summary>
    /// 事件桥队列容量
    /// </summary>
    private const int EventQueueCapacity = 256;

    /// <summary>
    /// 事件桥有界队列
    /// </summary>
    /// <remarks>
    /// 队满时入队返回假，调用方记录警告与投递失败。
    /// </remarks>
    private readonly Channel<(string EventName, object Payload, string? TenantId)> _eventQueue = Channel.CreateBounded<(string, object, string?)>(
        new BoundedChannelOptions(EventQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });

    /// <summary>
    /// 事件桥消费取消源
    /// </summary>
    private CancellationTokenSource? _eventPumpCancellation;

    /// <summary>
    /// 进程退出观察取消源
    /// </summary>
    private readonly CancellationTokenSource _exitWatchCancellation = new();

    /// <summary>
    /// 进程退出观察取消令牌
    /// </summary>
    public CancellationToken ExitWatchToken => _exitWatchCancellation.Token;

    /// <summary>
    /// 退出观察取消源是否已释放
    /// </summary>
    private int _exitWatchDisposed;

    /// <summary>
    /// 结束退出观察
    /// </summary>
    /// <remarks>
    /// 可重复调用，取消源已释放时忽略。
    /// </remarks>
    private void CancelExitWatch()
    {
        try
        {
            _exitWatchCancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// 尝试把事件写入有界队列
    /// </summary>
    /// <param name="eventName">事件类型名</param>
    /// <param name="payload">事件负载</param>
    /// <param name="tenantId">事件所属租户标识，空表示宿主域</param>
    /// <returns>队列未满且写入成功返回真</returns>
    public bool TryEnqueueEvent(string eventName, object payload, string? tenantId) => _eventQueue.Writer.TryWrite((eventName, payload, tenantId));

    /// <summary>
    /// 启动事件桥消费
    /// </summary>
    /// <param name="pump">消费委托</param>
    /// <exception cref="ArgumentNullException">消费委托为空时抛出</exception>
    public void StartEventPump(Func<ChannelReader<(string EventName, object Payload, string? TenantId)>, CancellationToken, Task> pump)
    {
        ArgumentNullException.ThrowIfNull(pump);
        _eventPumpCancellation = new CancellationTokenSource();
        _ = pump(_eventQueue.Reader, _eventPumpCancellation.Token);
    }

    /// <summary>
    /// 停止事件桥消费并完成队列
    /// </summary>
    public void StopEventPump()
    {
        _eventQueue.Writer.TryComplete();
        var cancellation = Interlocked.Exchange(ref _eventPumpCancellation, null);
        cancellation?.Cancel();
        cancellation?.Dispose();
    }

    /// <summary>
    /// Unix 进程组标识
    /// </summary>
    /// <remarks>
    /// Linux 与 macOS 为子进程组标识，确认失败时为 0。
    /// Windows 恒为 0。
    /// </remarks>
    public int UnixProcessGroupId { get; set; }

    /// <summary>
    /// 激活时使用的进程声明
    /// </summary>
    /// <remarks>
    /// 停机必须传入同一份，停止钩子与超时才能一致。
    /// </remarks>
    public FurionPluginProcess? Declaration { get; } = declaration;

    /// <summary>
    /// 释放互斥锁
    /// </summary>
    /// <remarks>
    /// 串行化优雅停止与整树终止，进程与句柄只释放一次。
    /// </remarks>
    private readonly SemaphoreSlim _releaseGate = new(1, 1);

    /// <summary>
    /// 进程与句柄是否已释放
    /// </summary>
    private int _released;

    /// <summary>
    /// 释放入口是否已进入
    /// </summary>
    private int _disposed;

    /// <summary>
    /// 单行输出字符上限，16384
    /// </summary>
    private const int MaxOutputLineChars = 16 * 1024;

    /// <summary>
    /// 单行输出缓存字节上限，65536
    /// </summary>
    private const int MaxOutputLineBytes = MaxOutputLineChars * 4;

    /// <summary>
    /// 输出流管道读取选项
    /// </summary>
    private static readonly StreamPipeReaderOptions s_outputPipeReaderOptions = new(leaveOpen: true);

    /// <summary>
    /// 输出接管取消源
    /// </summary>
    private CancellationTokenSource? _outputPumpCancellation;

    /// <summary>
    /// 开始输出接管
    /// </summary>
    /// <remarks>
    /// 逐行转发标准输出与标准错误，按单行与单流字节上限封顶。
    /// </remarks>
    /// <param name="outputBytesLimit">单流输出字节上限</param>
    public void BeginOutputCapture(int outputBytesLimit)
    {
        _outputPumpCancellation = new CancellationTokenSource();
        var cancellationToken = _outputPumpCancellation.Token;
        _ = Task.WhenAll(
            PumpOutputAsync(Process.StandardOutput.BaseStream, stdoutCapture, outputBytesLimit, isError: false, cancellationToken),
            PumpOutputAsync(Process.StandardError.BaseStream, stderrCapture, outputBytesLimit, isError: true, cancellationToken));
    }

    /// <summary>
    /// 逐行读取一个输出流并转发
    /// </summary>
    /// <remarks>
    /// 单行超过 16384 字符的部分丢弃，内存不随超长行增长。
    /// </remarks>
    /// <param name="stream">子进程输出流</param>
    /// <param name="capture">这个输出流的计数状态</param>
    /// <param name="limit">单流字节上限</param>
    /// <param name="isError">是否来自标准错误流</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task PumpOutputAsync(Stream stream, OutputCapture capture, int limit, bool isError, CancellationToken cancellationToken)
    {
        var reader = PipeReader.Create(stream, s_outputPipeReaderOptions);
        var lineBuffer = ArrayPool<byte>.Shared.Rent(MaxOutputLineBytes);
        var lineLength = 0;
        var lineTruncated = false;
        try
        {
            while (true)
            {
                var result = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (result.IsCanceled)
                {
                    return;
                }

                var remaining = result.Buffer;
                while (true)
                {
                    var newline = remaining.PositionOf((byte)'\n');
                    if (newline is null)
                    {
                        AppendLineSegment(remaining, lineBuffer, ref lineLength, ref lineTruncated);
                        break;
                    }

                    AppendLineSegment(remaining.Slice(remaining.Start, newline.Value), lineBuffer, ref lineLength, ref lineTruncated);
                    ForwardLine(lineBuffer, lineLength, stripCarriageReturn: true, lineTruncated, capture, limit, isError);
                    lineLength = 0;
                    lineTruncated = false;
                    remaining = remaining.Slice(remaining.GetPosition(1, newline.Value));
                }

                reader.AdvanceTo(result.Buffer.End, result.Buffer.End);
                if (result.IsCompleted)
                {
                    break;
                }
            }

            if (lineLength > 0)
            {
                ForwardLine(lineBuffer, lineLength, stripCarriageReturn: false, lineTruncated, capture, limit, isError);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
        {
            logger.LogDebug(exception, "Reading the output stream of external plugin {PluginId} stopped before the process exited.", PluginId);
        }
        finally
        {
            reader.Complete();
            ArrayPool<byte>.Shared.Return(lineBuffer);
        }
    }

    /// <summary>
    /// 把一段输出追加到当前行缓存
    /// </summary>
    /// <param name="source">待追加的字节段</param>
    /// <param name="buffer">行缓存</param>
    /// <param name="length">当前行长</param>
    /// <param name="truncated">当前行是否已截断</param>
    private static void AppendLineSegment(ReadOnlySequence<byte> source, byte[] buffer, ref int length, ref bool truncated)
    {
        foreach (var memory in source)
        {
            var span = memory.Span;
            var remaining = MaxOutputLineBytes - length;
            if (remaining == 0)
            {
                truncated = true;
                return;
            }

            var take = Math.Min(span.Length, remaining);
            span[..take].CopyTo(buffer.AsSpan(length));
            length += take;
            if (take < span.Length)
            {
                truncated = true;
                return;
            }
        }
    }

    /// <summary>
    /// 解码并转发一行输出
    /// </summary>
    /// <param name="buffer">行缓存</param>
    /// <param name="length">行长</param>
    /// <param name="stripCarriageReturn">是否去掉行尾回车</param>
    /// <param name="truncated">本行是否已截断</param>
    /// <param name="capture">这个输出流的计数状态</param>
    /// <param name="limit">单流字节上限</param>
    /// <param name="isError">是否来自标准错误流</param>
    private void ForwardLine(byte[] buffer, int length, bool stripCarriageReturn, bool truncated,
        OutputCapture capture, int limit, bool isError)
    {
        if (stripCarriageReturn && length > 0 && buffer[length - 1] == (byte)'\r')
        {
            length--;
        }

        var line = length == 0 ? string.Empty : Encoding.UTF8.GetString(buffer, 0, length);
        if (line.Length > MaxOutputLineChars)
        {
            line = line[..MaxOutputLineChars];
            truncated = true;
        }

        Forward(line, Encoding.UTF8.GetByteCount(line), capture, limit, isError);
        if (truncated)
        {
            logger.LogWarning("External plugin {PluginId} emitted an output line longer than {Limit} characters; the rest of the line was discarded.", PluginId, MaxOutputLineChars);
        }
    }

    /// <summary>
    /// 在限时内等待进程退出
    /// </summary>
    /// <remarks>
    /// 超时后取消等待并返回进程是否已退出。
    /// </remarks>
    /// <param name="timeout">等待上限</param>
    /// <returns>进程已退出或句柄已释放时返回真</returns>
    private async Task<bool> WaitForExitWithinAsync(TimeSpan timeout)
    {
        try
        {
            using var cancellation = new CancellationTokenSource();
            var wait = Process.WaitForExitAsync(cancellation.Token);
            var delay = Task.Delay(timeout, timeProvider, cancellation.Token);
            var completed = await Task.WhenAny(wait, delay).ConfigureAwait(false);
            if (completed == wait)
            {
                await wait.ConfigureAwait(false);
                return true;
            }

            await cancellation.CancelAsync().ConfigureAwait(false);
            try { await wait.ConfigureAwait(false); } catch (OperationCanceledException) { }
            return HasExitedSafely();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
        {
            return HasExitedSafely();
        }
    }

    /// <summary>
    /// 释放锁等待上限，10 秒
    /// </summary>
    /// <remarks>
    /// 超时即放弃本次释放并记警告，由持锁的调用方释放。
    /// </remarks>
    private static readonly TimeSpan s_releaseGateTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 整树终止后等待进程退出的上限，5 秒
    /// </summary>
    /// <remarks>
    /// 到点仍未退出就释放句柄并记警告。
    /// </remarks>
    private static readonly TimeSpan s_exitWaitTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 优雅停止进程
    /// </summary>
    /// <remarks>
    /// 超时或优雅停止失败都终止整棵进程树。
    /// 进程已退出也释放句柄，并发停止只释放一次。
    /// </remarks>
    /// <param name="declaration">进程声明</param>
    /// <param name="httpClient">共享 HTTP 客户端</param>
    /// <param name="shutdownTimeoutSeconds">优雅退出等待上限秒数，已钳制到大脑停止限时</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task StopAsync(FurionPluginProcess? declaration, HttpClient httpClient, int shutdownTimeoutSeconds, CancellationToken cancellationToken)
    {
        try
        {
            await StopCoreAsync(declaration, httpClient, shutdownTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Graceful stop of external plugin {PluginId} was canceled; the process tree is terminated anyway.", PluginId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Graceful stop of external plugin {PluginId} failed; the process tree is terminated anyway.", PluginId);
        }

        try
        {
            await KillTreeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Terminating the process tree of external plugin {PluginId} failed; the port may stay occupied until the host restarts.", PluginId);
        }
    }

    /// <summary>
    /// 优雅停止的执行体
    /// </summary>
    /// <param name="declaration">进程声明</param>
    /// <param name="httpClient">共享 HTTP 客户端</param>
    /// <param name="shutdownTimeoutSeconds">优雅退出等待上限秒数</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task StopCoreAsync(FurionPluginProcess? declaration, HttpClient httpClient, int shutdownTimeoutSeconds, CancellationToken cancellationToken)
    {
        await _releaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _released) != 0)
            {
                return;
            }

            Volatile.Write(ref _stopping, true);
            var deadline = timeProvider.GetUtcNow().AddSeconds(shutdownTimeoutSeconds);
            if (!HasExitedSafely())
            {
                var shutdown = declaration?.Shutdown;
                if (shutdown is not null)
                {
                    var hookRemaining = deadline - timeProvider.GetUtcNow();
                    if (hookRemaining <= TimeSpan.Zero)
                    {
                        logger.LogWarning("Shutdown of external plugin {PluginId} has no remaining time before the shutdown hook; the process tree will be terminated.", PluginId);
                        return;
                    }

                    var hookPath = FurionExternalProcessPublicPath.Combine(PublicBasePath, shutdown.Path);
                    var hookRequest = new HttpRequestMessage(new HttpMethod(shutdown.Method), FurionLoopbackAddress.Url(Port, hookPath));
                    hookRequest.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, ChannelToken);
                    using var hookCts = new CancellationTokenSource(hookRemaining);
                    var hook = httpClient.SendAsync(hookRequest, hookCts.Token);
                    _ = hook.ContinueWith(
                        static (task, state) =>
                        {
                            var request = (HttpRequestMessage)state!;
                            try
                            {
                                if (task.IsFaulted || task.IsCanceled)
                                {
                                    _ = task.Exception;
                                    return;
                                }

                                task.Result.Dispose();
                            }
                            finally
                            {
                                request.Dispose();
                            }
                        },
                        hookRequest,
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                    var hookDone = await Task.WhenAny(hook, Task.Delay(hookRemaining, timeProvider, hookCts.Token)).ConfigureAwait(false);
                    if (hookDone != hook)
                    {
                        logger.LogWarning("Shutdown hook of external plugin {PluginId} timed out; the process tree will be terminated.", PluginId);
                    }

                    await hookCts.CancelAsync();
                }

                var exitRemaining = deadline - timeProvider.GetUtcNow();
                if (exitRemaining <= TimeSpan.Zero)
                {
                    logger.LogWarning("External plugin {PluginId} consumed the shutdown window in its shutdown hook; the process tree will be terminated.", PluginId);
                    return;
                }

                if (!await WaitForExitWithinAsync(exitRemaining).ConfigureAwait(false))
                {
                    logger.LogWarning("External plugin {PluginId} did not exit within the shutdown window; the process tree will be terminated.", PluginId);
                }
            }
        }
        finally
        {
            _releaseGate.Release();
        }
    }

    /// <summary>
    /// 整树终止并释放句柄
    /// </summary>
    /// <remarks>
    /// 超时仍释放句柄，重复调用或与优雅停止并发时只释放一次。
    /// </remarks>
    public async Task KillTreeAsync()
    {
        using var gateTimeout = new CancellationTokenSource(s_releaseGateTimeout);
        try
        {
            await _releaseGate.WaitAsync(gateTimeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("External plugin {PluginId} was not terminated because the release gate stayed busy past the bounded wait; the holder completes the release.", PluginId);
            return;
        }

        try
        {
            if (Volatile.Read(ref _released) != 0)
            {
                return;
            }

            Volatile.Write(ref _stopping, true);
            if (!HasExitedSafely())
            {
                try
                {
                    FurionProcessTree.SignalTree(this, graceful: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                {
                    logger.LogDebug("Terminating external plugin {PluginId} raced with its own exit; treated as no-op.", PluginId);
                }

                try
                {
                    if (await WaitForExitWithinAsync(s_exitWaitTimeout).ConfigureAwait(false))
                    {
                        return;
                    }

                    try
                    {
                        FurionProcessTree.SignalTree(this, graceful: false);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                    {
                        logger.LogDebug("The forced tree termination of external plugin {PluginId} raced with its own release; treated as no-op.", PluginId);
                    }

                    logger.LogWarning("External plugin {PluginId} did not exit after the tree termination; the handle is released anyway.", PluginId);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                {
                    logger.LogDebug("The process handle of external plugin {PluginId} was released before the exit wait completed.", PluginId);
                }
            }
        }
        finally
        {
            ReleaseProcessResources();
            _releaseGate.Release();
        }
    }

    /// <summary>
    /// 读取进程是否已退出
    /// </summary>
    /// <remarks>
    /// 句柄已释放、平台报告无效句柄或进程对象已失效时按已退出处理。
    /// </remarks>
    /// <returns>已退出或句柄已释放时为真</returns>
    internal bool HasExitedSafely()
    {
        try
        {
            return Process.HasExited;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
        {
            return true;
        }
    }

    /// <summary>
    /// 释放进程句柄
    /// </summary>
    /// <remarks>
    /// 重复调用只由第一次调用释放，进程与句柄各释放一次。
    /// </remarks>
    private void ReleaseProcessResources()
    {
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return;
        }

        CancelExitWatch();
        Process.Dispose();
    }

    /// <summary>
    /// 释放条目
    /// </summary>
    /// <remarks>
    /// 可重复调用，事件桥、输出接管与进程句柄都只释放一次。
    /// 退出观察令牌随条目释放失效。
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        EventBridge?.Dispose();
        EventBridge = null;
        StopEventPump();

        var cancellation = Interlocked.Exchange(ref _outputPumpCancellation, null);
        cancellation?.Cancel();
        cancellation?.Dispose();

        _logs.Dispose();
        ReleaseProcessResources();
        if (Interlocked.Exchange(ref _exitWatchDisposed, 1) == 0)
        {
            _exitWatchCancellation.Dispose();
        }
    }

    /// <summary>
    /// 标准输出计数状态
    /// </summary>
    private readonly OutputCapture stdoutCapture = new();

    /// <summary>
    /// 标准错误计数状态
    /// </summary>
    private readonly OutputCapture stderrCapture = new();

    /// <summary>
    /// 转发一行输出到宿主日志
    /// </summary>
    /// <param name="line">输出行</param>
    /// <param name="byteCount">输出行的 UTF-8 字节数</param>
    /// <param name="capture">这个输出流的计数状态</param>
    /// <param name="limit">单流字节上限</param>
    /// <param name="isError">是否来自标准错误流</param>
    private void Forward(string line, int byteCount, OutputCapture capture, int limit, bool isError)
    {
        if (!capture.TryAdd(byteCount, limit))
        {
            if (capture.MarkTruncated())
            {
                logger.LogWarning("External plugin {PluginId} output exceeded the {Limit} byte limit and was truncated.", PluginId, limit);
            }

            return;
        }

        _logs.Write(line, isError);
    }

    /// <summary>
    /// 单个输出流的字节计数
    /// </summary>
    private sealed class OutputCapture
    {
        /// <summary>
        /// 已累计字节数
        /// </summary>
        private long _bytes;

        /// <summary>
        /// 是否已标记截断
        /// </summary>
        private bool _truncated;

        /// <summary>
        /// 累加一行的字节数
        /// </summary>
        /// <param name="added">本行字节数</param>
        /// <param name="limit">单流字节上限</param>
        /// <returns>未超上限为真，超上限为假</returns>
        public bool TryAdd(int added, int limit)
        {
            _bytes += added;
            return _bytes <= limit;
        }

        /// <summary>
        /// 标记截断
        /// </summary>
        /// <returns>第一次截断时为真</returns>
        public bool MarkTruncated()
        {
            if (_truncated)
            {
                return false;
            }

            _truncated = true;
            return true;
        }
    }
}
