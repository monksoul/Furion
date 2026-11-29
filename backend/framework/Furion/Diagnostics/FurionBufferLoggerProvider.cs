// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Threading.Channels;

namespace Furion.Diagnostics;

/// <summary>
/// 把日志写入内存缓冲的日志提供者
/// </summary>
/// <remarks>
/// 队列容量 2048。
/// 队列写满时丢弃最旧日志，不阻塞写日志的线程。
/// 释放时最多等待后台任务收尾 1 秒，超时丢弃队列余量。
/// </remarks>
internal sealed class FurionBufferLoggerProvider : ILoggerProvider
{
    /// <summary>
    /// 异步队列容量
    /// </summary>
    internal const int ChannelCapacity = 2048;

    /// <summary>
    /// 后台任务收尾等待上限，1 秒
    /// </summary>
    private static readonly TimeSpan s_drainStopWait = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 日志最终落入的环形缓冲
    /// </summary>
    private readonly FurionLogBuffer _buffer;

    /// <summary>
    /// 逐出观测器，空时不记录通道逐出指标
    /// </summary>
    private readonly FurionEvictionObserver? _eviction;

    /// <summary>
    /// 日志异步队列
    /// </summary>
    private readonly Channel<FurionLogRecord> _channel;

    /// <summary>
    /// 关闭通知用的取消源
    /// </summary>
    private readonly CancellationTokenSource _cts = new();

    /// <summary>
    /// 把队列记录写入缓冲的后台任务
    /// </summary>
    private readonly Task? _drain;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 采集的最低日志级别
    /// </summary>
    private readonly LogLevel _minimumLevel;

    /// <summary>
    /// 采集的类别前缀白名单，空表示不过滤类别
    /// </summary>
    private readonly IReadOnlyList<string>? _categoryPrefixes;

    /// <summary>
    /// 初始化日志提供者
    /// </summary>
    /// <param name="buffer">日志缓冲</param>
    /// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
    /// <param name="eviction">逐出观测器，空时不记录通道逐出指标，默认空</param>
    /// <param name="startDrain">是否启动后台搬移任务，默认真</param>
    /// <param name="minimumLevel">采集的最低日志级别，默认 <see cref="LogLevel.Trace" /></param>
    /// <param name="categoryPrefixes">采集的类别前缀白名单，空表示不过滤类别，默认空</param>
    /// <exception cref="ArgumentNullException">日志缓冲为空时抛出</exception>
    public FurionBufferLoggerProvider(FurionLogBuffer buffer, TimeProvider? timeProvider = null, FurionEvictionObserver? eviction = null, bool startDrain = true,
        LogLevel minimumLevel = LogLevel.Trace, IReadOnlyList<string>? categoryPrefixes = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _buffer = buffer;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _eviction = eviction;
        _minimumLevel = minimumLevel;
        _categoryPrefixes = categoryPrefixes is { Count: > 0 } ? categoryPrefixes : null;
        _channel = Channel.CreateBounded<FurionLogRecord>(new BoundedChannelOptions(ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
        if (startDrain)
        {
            _drain = Task.Run(DrainAsync);
        }
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new BufferLogger(this, categoryName);

    /// <summary>
    /// 入队一条日志记录
    /// </summary>
    /// <param name="record">日志记录</param>
    internal void Enqueue(FurionLogRecord record)
    {
        if (_channel.Reader.Count >= ChannelCapacity)
        {
            _eviction?.LogChannel();
        }

        _channel.Writer.TryWrite(record);
    }

    /// <summary>
    /// 读取队列写入缓冲
    /// </summary>
    private async Task DrainAsync()
    {
        try
        {
            await foreach (var record in _channel.Reader.ReadAllAsync(_cts.Token).ConfigureAwait(false))
            {
                try
                {
                    _buffer.Append(record);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _eviction?.LogDrainFailure();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _eviction?.LogDrainFailure(exception);
        }
    }

    /// <summary>
    /// 是否已释放
    /// </summary>
    private int _disposed;

    /// <inheritdoc />
    /// <remarks>
    /// 可重复调用，只有首次生效。
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _channel.Writer.TryComplete();
        if (_drain is not null)
        {
            try
            {
                _drain.Wait(s_drainStopWait);
            }
            catch (AggregateException)
            {
            }
        }

        var pending = _channel.Reader.Count;
        if (pending > 0)
        {
            _eviction?.LogChannelDropped(pending);
        }

        _cts.Cancel();
        _cts.Dispose();
    }

    /// <summary>
    /// 判断类别是否命中采集白名单
    /// </summary>
    /// <param name="category">日志类别</param>
    /// <returns>命中或未配置白名单时返回真</returns>
    private bool MatchesCategory(string category)
    {
        if (_categoryPrefixes is null)
        {
            return true;
        }

        if (string.IsNullOrEmpty(category))
        {
            return false;
        }

        foreach (var prefix in _categoryPrefixes)
        {
            if (category.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 解析插件类别里的插件标识
    /// </summary>
    /// <param name="category">日志类别</param>
    /// <returns>插件标识，非插件类别时为空</returns>
    private static string? ResolvePluginIdFromCategory(string category)
    {
        if (!category.StartsWith(FurionLogCategories.PluginPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var remainder = category[FurionLogCategories.PluginPrefix.Length..];
        var separator = remainder.IndexOf('.');
        var pluginId = separator < 0 ? remainder : remainder[..separator];
        return string.IsNullOrWhiteSpace(pluginId) ? null : pluginId;
    }

    /// <summary>
    /// 写入所属日志提供者的记录器
    /// </summary>
    /// <remarks>
    /// 日志级别为 <see cref="LogLevel.None" /> 时直接丢弃。
    /// </remarks>
    private sealed class BufferLogger : ILogger
    {
        /// <summary>
        /// 所属日志提供者
        /// </summary>
        private readonly FurionBufferLoggerProvider _provider;

        /// <summary>
        /// 日志来源分类名，通常是写日志的类名
        /// </summary>
        private readonly string _category;

        /// <summary>
        /// 初始化日志记录器
        /// </summary>
        /// <param name="provider">日志提供者</param>
        /// <param name="category">分类名</param>
        public BufferLogger(FurionBufferLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.None)
            {
                return;
            }

            if (logLevel < _provider._minimumLevel || !_provider.MatchesCategory(_category))
            {
                return;
            }

            var message = FurionLogBuffer.TruncateMessage(formatter(state, exception) ?? string.Empty);
            if (string.IsNullOrWhiteSpace(message))
            {
                message = "(empty log message)";
            }

            var exceptionText = FurionLogBuffer.TruncateException(exception?.ToString());
            var category = string.IsNullOrWhiteSpace(_category) ? "(unknown category)" : _category;
            var pluginId = FurionAmbientPluginContext.GetPluginId() ?? ResolvePluginIdFromCategory(category);
            _provider.Enqueue(new FurionLogRecord(
                Guid.NewGuid(),
                _provider._timeProvider.GetUtcNow(),
                logLevel,
                message,
                category,
                exceptionText,
                pluginId));
        }
    }

    /// <summary>
    /// 什么都不做的日志作用域
    /// </summary>
    private sealed class NullScope : IDisposable
    {
        /// <summary>
        /// 单例
        /// </summary>
        public static readonly NullScope Instance = new();

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
