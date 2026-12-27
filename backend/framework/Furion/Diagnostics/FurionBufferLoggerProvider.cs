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
    /// 当前异步流的结构化作用域栈
    /// </summary>
    private readonly AsyncLocal<ScopeFrame?> _scope = new();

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
        /// 分类是否命中采集白名单
        /// </summary>
        private readonly bool _categoryEnabled;

        /// <summary>
        /// 初始化日志记录器
        /// </summary>
        /// <param name="provider">日志提供者</param>
        /// <param name="category">分类名</param>
        public BufferLogger(FurionBufferLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
            _categoryEnabled = provider.MatchesCategory(category);
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            if (state is not IEnumerable<KeyValuePair<string, object?>> values)
            {
                return NullScope.Instance;
            }

            var properties = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var pair in values)
            {
                if (string.Equals(pair.Key, "{OriginalFormat}", StringComparison.Ordinal))
                {
                    continue;
                }

                properties[pair.Key] = pair.Value?.ToString();
            }

            var frame = new ScopeFrame(_provider, _provider._scope.Value, properties);
            _provider._scope.Value = frame;
            return frame;
        }

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) =>
            logLevel != LogLevel.None && logLevel >= _provider._minimumLevel && _categoryEnabled;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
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
            var properties = CaptureProperties(state, out var secretValues);
            if (secretValues is not null)
            {
                foreach (var secretValue in secretValues)
                {
                    if (!string.IsNullOrEmpty(secretValue))
                    {
                        message = message.Replace(secretValue, "***", StringComparison.Ordinal);
                    }
                }
            }

            _provider.Enqueue(new FurionLogRecord(
                Guid.NewGuid(),
                _provider._timeProvider.GetUtcNow(),
                logLevel,
                message,
                category,
                exceptionText,
                pluginId,
                properties));
        }

        /// <summary>
        /// 汇总作用域与状态里的结构化属性，敏感键值打码
        /// </summary>
        /// <param name="state">日志状态</param>
        /// <param name="secretValues">收集到的敏感原文，供调用方从消息里抹除，没有敏感值时为空</param>
        /// <returns>结构化属性，没有属性时为空</returns>
        private IReadOnlyDictionary<string, string?>? CaptureProperties<TState>(TState state, out List<string>? secretValues)
        {
            secretValues = null;
            Dictionary<string, string?>? properties = null;
            var frame = _provider._scope.Value;
            if (frame is not null)
            {
                var frames = new List<ScopeFrame>();
                for (; frame is not null; frame = frame.Parent)
                {
                    frames.Add(frame);
                }

                for (var index = frames.Count - 1; index >= 0; index--)
                {
                    foreach (var pair in frames[index].Properties)
                    {
                        properties ??= new Dictionary<string, string?>(StringComparer.Ordinal);
                        AddProperty(properties, pair.Key, pair.Value, ref secretValues);
                    }
                }
            }

            if (state is IEnumerable<KeyValuePair<string, object?>> values)
            {
                foreach (var pair in values)
                {
                    if (string.Equals(pair.Key, "{OriginalFormat}", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    properties ??= new Dictionary<string, string?>(StringComparer.Ordinal);
                    AddProperty(properties, pair.Key, pair.Value?.ToString(), ref secretValues);
                }
            }

            return properties;
        }

        /// <summary>
        /// 写入一个结构化属性，敏感键按掩码保存
        /// </summary>
        /// <param name="properties">属性集合</param>
        /// <param name="key">键</param>
        /// <param name="value">值</param>
        /// <param name="secretValues">收集到的敏感原文</param>
        private static void AddProperty(Dictionary<string, string?> properties, string key, string? value, ref List<string>? secretValues)
        {
            var name = key.Trim('{', '}');
            if (FurionSecretKeyMatcher.IsSecret(name))
            {
                if (!string.IsNullOrEmpty(value))
                {
                    (secretValues ??= []).Add(value);
                }

                properties[name] = "***";
                return;
            }

            properties[name] = value;
        }
    }

    /// <summary>
    /// 一句日志的结构化作用域帧
    /// </summary>
    private sealed class ScopeFrame : IDisposable
    {
        /// <summary>
        /// 所属日志提供者
        /// </summary>
        private readonly FurionBufferLoggerProvider _provider;

        /// <summary>
        /// 初始化作用域帧
        /// </summary>
        /// <param name="provider">所属日志提供者</param>
        /// <param name="parent">外层作用域，没有时为空</param>
        /// <param name="properties">作用域属性</param>
        public ScopeFrame(FurionBufferLoggerProvider provider, ScopeFrame? parent, IReadOnlyDictionary<string, string?> properties)
        {
            _provider = provider;
            Parent = parent;
            Properties = properties;
        }

        /// <summary>
        /// 外层作用域
        /// </summary>
        public ScopeFrame? Parent { get; }

        /// <summary>
        /// 作用域属性
        /// </summary>
        public IReadOnlyDictionary<string, string?> Properties { get; }

        /// <inheritdoc />
        public void Dispose() => _provider._scope.Value = Parent;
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
