// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件处理中请求跟踪器
/// </summary>
/// <remarks>
/// 登记每个插件正在处理的请求。
/// 插件禁用或卸载时立刻取消这个插件的全部请求并断开连接。
/// 长连接与豁免的发起方请求不参与排空等待，停用时只断开长连接。
/// </remarks>
internal sealed class FurionPluginRequestTracker
{
    /// <summary>
    /// 按插件分桶的处理中请求
    /// </summary>
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<long, FurionPluginRequestEntry>> _requests =
        new(StringComparer.Ordinal);

    /// <summary>
    /// 已退役插件标记
    /// </summary>
    /// <remarks>
    /// 退役后晚到的登记立即取消，重新激活时清除标记。
    /// </remarks>
    private readonly ConcurrentDictionary<string, byte> _retired = new(StringComparer.Ordinal);

    /// <summary>
    /// 按插件统计已登记且尚未释放的普通请求数
    /// </summary>
    /// <remarks>
    /// 只统计普通请求，长连接请求与豁免的发起方请求单独处理，不参与停用前的排空等待。
    /// </remarks>
    private readonly ConcurrentDictionary<string, int> _active = new(StringComparer.Ordinal);

    /// <summary>
    /// 按插件统计已登记且尚未释放的长连接请求数
    /// </summary>
    /// <remarks>
    /// 长连接指 SSE 流、SignalR 连接与 WebSocket 升级请求。
    /// </remarks>
    private readonly ConcurrentDictionary<string, int> _longLived = new(StringComparer.Ordinal);

    /// <summary>
    /// 按插件的在途请求清零信号
    /// </summary>
    /// <remarks>
    /// 请求数归零时完成，供停用等待。
    /// </remarks>
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _drains = new(StringComparer.Ordinal);

    /// <summary>
    /// 保护请求计数与排空信号的同步锁
    /// </summary>
    private readonly Lock _drainSync = new();

    /// <summary>
    /// 当前执行上下文排除批量取消的请求序号
    /// </summary>
    /// <remarks>
    /// 插件升级自身时，发起升级的请求不能被批量取消，否则响应写不出。
    /// </remarks>
    private static readonly AsyncLocal<ExemptionState?> s_exemption = new();

    /// <summary>
    /// 请求序号到请求结束回调的映射
    /// </summary>
    private readonly ConcurrentDictionary<long, Action> _releaseCallbacks = new();

    /// <summary>
    /// 请求序号
    /// </summary>
    private long _sequence;

    /// <summary>
    /// 登记处理中的请求
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>登记句柄，供请求结束时注销</returns>
    /// <exception cref="ArgumentNullException">插件标识或上下文为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginRequestIdentity Register(string pluginId, HttpContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(context);
        var id = Interlocked.Increment(ref _sequence);
        var longLived = FurionLongLivedRequest.IsLongLived(context);
        var entry = new FurionPluginRequestEntry(new CancellationTokenSource(), longLived);
        if (longLived)
        {
            _longLived.AddOrUpdate(pluginId, 1, static (_, count) => count + 1);
        }
        else
        {
            lock (_drainSync)
            {
                _ = _drains.GetOrAdd(pluginId,
                    static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
                _active.AddOrUpdate(pluginId, 1, static (_, count) => count + 1);
            }
        }

        if (_retired.ContainsKey(pluginId))
        {
            _ = TryCancel(entry.Cancellation);
            return new FurionPluginRequestIdentity(id, entry);
        }

        var bucket = _requests.GetOrAdd(pluginId,
            static _ => new ConcurrentDictionary<long, FurionPluginRequestEntry>());
        bucket[id] = entry;

        if (_retired.ContainsKey(pluginId)
            || !_requests.TryGetValue(pluginId, out var current)
            || !ReferenceEquals(current, bucket))
        {
            bucket.TryRemove(id, out _);
            _ = TryCancel(entry.Cancellation);
        }

        return new FurionPluginRequestIdentity(id, entry);
    }

    /// <summary>
    /// 注销处理中请求
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="handle">登记句柄</param>
    /// <exception cref="ArgumentNullException">登记句柄为空时抛出</exception>
    public void Release(string pluginId, FurionPluginRequestIdentity handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (_requests.TryGetValue(pluginId, out var bucket))
        {
            bucket.TryRemove(handle.Id, out _);
        }

        if (handle.LongLived)
        {
            _ = _longLived.AddOrUpdate(pluginId, 0, static (_, count) => count > 1 ? count - 1 : 0);
            _longLived.TryRemove(new KeyValuePair<string, int>(pluginId, 0));
        }
        else if (handle.Entry.TryTakeDrainCount())
        {
            ReleaseDrainCount(pluginId);
        }

        if (_releaseCallbacks.TryRemove(handle.Id, out var releaseCallback))
        {
            try
            {
                releaseCallback();
            }
            catch (Exception)
            {
            }
        }

        handle.Cancellation.Dispose();
    }

    /// <summary>
    /// 登记请求结束回调
    /// </summary>
    /// <remarks>
    /// 请求已结束时回调不会执行。
    /// </remarks>
    /// <param name="requestId">请求序号</param>
    /// <param name="callback">请求结束回调</param>
    /// <exception cref="ArgumentNullException">回调为空时抛出</exception>
    internal void RegisterReleaseCallback(long requestId, Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _releaseCallbacks[requestId] = callback;
    }

    /// <summary>
    /// 移除尚未执行的请求结束回调
    /// </summary>
    /// <param name="requestId">请求序号</param>
    /// <returns>移除登记时返回真</returns>
    internal bool RemoveReleaseCallback(long requestId) => _releaseCallbacks.TryRemove(requestId, out _);

    /// <summary>
    /// 取消插件全部处理中请求
    /// </summary>
    /// <remarks>
    /// 取消令牌立即置位，插件内以请求令牌为准的数据库操作与 HTTP 调用随之停止。
    /// 长连接请求同样被取消，已自行结束的请求静默跳过且不计入取消数。
    /// 当前执行上下文标记为排除的发起方请求自身不被取消。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>被取消的请求数</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public int CancelAll(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        _retired[pluginId] = 0;
        if (!_requests.TryRemove(pluginId, out var bucket))
        {
            return 0;
        }

        var canceled = 0;
        foreach (var (requestId, entry) in bucket)
        {
            if (s_exemption.Value is { RequestId: var exemptRequestId } && requestId == exemptRequestId)
            {
                continue;
            }

            if (TryCancel(entry.Cancellation))
            {
                canceled++;
            }
        }

        return canceled;
    }

    /// <summary>
    /// 断开插件的长连接请求
    /// </summary>
    /// <remarks>
    /// 升级与停用开始时调用，只取消长连接请求，普通在途请求留给排空等待。
    /// 客户端在连接断开后自行重连，已自行结束的请求静默跳过且不计入断开数。
    /// 当前执行上下文标记为排除的发起方请求自身不被断开。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>被断开的连接数</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public int CancelLongLived(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (!_requests.TryGetValue(pluginId, out var bucket))
        {
            return 0;
        }

        var disconnected = 0;
        foreach (var (requestId, entry) in bucket)
        {
            if (!entry.LongLived
                || (s_exemption.Value is { RequestId: var exemptRequestId } && requestId == exemptRequestId))
            {
                continue;
            }

            if (bucket.TryRemove(new KeyValuePair<long, FurionPluginRequestEntry>(requestId, entry))
                && TryCancel(entry.Cancellation))
            {
                disconnected++;
            }
        }

        return disconnected;
    }

    /// <summary>
    /// 清除插件退役标记
    /// </summary>
    /// <remarks>
    /// 插件重新激活完成后调用，之后的请求重新纳入登记。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Resume(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        _retired.TryRemove(pluginId, out _);
    }

    /// <summary>
    /// 忘记插件的退役标记
    /// </summary>
    /// <remarks>
    /// 插件彻底卸载后调用。
    /// 插件只是停用时不要调用，退役标记要继续拦截晚到的登记。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal void Forget(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        _retired.TryRemove(pluginId, out _);
    }

    /// <summary>
    /// 标记当前上下文排除批量取消与排空的请求
    /// </summary>
    /// <remarks>
    /// 发起方请求在升级返回前不会结束，登记豁免时即退出排空计数。
    /// 标记在释放句柄时复位，跨异步续体传播。
    /// </remarks>
    /// <param name="requestId">排除的请求序号</param>
    /// <param name="pluginId">被停用的插件标识</param>
    /// <returns>复位标记的释放句柄</returns>
    internal IDisposable ExemptCurrent(long requestId, string pluginId)
    {
        var previous = s_exemption.Value;
        s_exemption.Value = new ExemptionState(requestId, pluginId);
        if (_requests.TryGetValue(pluginId, out var bucket)
            && bucket.TryGetValue(requestId, out var entry)
            && entry.TryTakeDrainCount())
        {
            ReleaseDrainCount(pluginId);
        }

        return new ExemptionScope(previous);
    }

    /// <summary>
    /// 递减在途排空计数并在归零时完成排空信号
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    private void ReleaseDrainCount(string pluginId)
    {
        TaskCompletionSource? drain = null;
        lock (_drainSync)
        {
            var remaining = _active.AddOrUpdate(pluginId, 0, static (_, count) => count > 1 ? count - 1 : 0);
            if (remaining != 0)
            {
                return;
            }

            _active.TryRemove(new KeyValuePair<string, int>(pluginId, 0));
            _ = _drains.TryRemove(pluginId, out drain);
        }

        drain?.TrySetResult();
    }

    /// <summary>
    /// 一次请求豁免的状态
    /// </summary>
    /// <param name="RequestId">请求序号</param>
    /// <param name="PluginId">被停用的插件标识</param>
    private readonly record struct ExemptionState(long RequestId, string PluginId);

    /// <summary>
    /// 释放时复位排除标记的作用域
    /// </summary>
    /// <param name="previous">进入本作用域前的排除标记，释放时原样恢复</param>
    private sealed class ExemptionScope(ExemptionState? previous) : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        private bool _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            s_exemption.Value = previous;
        }
    }

    /// <summary>
    /// 取消一个请求取消源
    /// </summary>
    /// <remarks>
    /// 只取消不释放，释放权归请求自己。
    /// 已结束的请求可能在竞态窗口内释放了取消源，重复取消静默跳过。
    /// 回调抛出的异常聚合为 <see cref="AggregateException" />，按已取消处理且不冒泡。
    /// </remarks>
    /// <param name="cancellation">请求取消源</param>
    /// <returns>实际取消返回真，取消源已释放返回假</returns>
    private static bool TryCancel(CancellationTokenSource cancellation)
    {
        try
        {
            cancellation.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        catch (AggregateException)
        {
            return true;
        }
    }

    /// <summary>
    /// 读取归属插件的处理中请求数
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>处理中请求数</returns>
    internal int Count(string pluginId) => _requests.TryGetValue(pluginId, out var bucket) ? bucket.Count : 0;

    /// <summary>
    /// 读取归属插件已登记且尚未释放的普通请求数
    /// </summary>
    /// <remarks>
    /// 批量取消后计数仍保留，供停用等待。
    /// 长连接请求不计入这个数，停用不等待这类请求结束。
    /// 豁免的发起方请求在豁免时退出计数。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>未释放的普通请求数</returns>
    internal int ActiveCount(string pluginId) => _active.GetValueOrDefault(pluginId, 0);

    /// <summary>
    /// 等待插件的在途请求清零
    /// </summary>
    /// <remarks>
    /// 没有在途请求时立即完成。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    internal Task WaitForDrainAsync(string pluginId)
        => _drains.TryGetValue(pluginId, out var drain) ? drain.Task : Task.CompletedTask;

    /// <summary>
    /// 读取全部插件的处理中请求数
    /// </summary>
    /// <remarks>
    /// 普通请求与长连接请求都计入。
    /// </remarks>
    internal int TotalCount
    {
        get
        {
            var total = 0;
            foreach (var count in _active.Values)
            {
                total += count;
            }

            foreach (var count in _longLived.Values)
            {
                total += count;
            }

            return total;
        }
    }
}
