// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;
using System.Globalization;

namespace Furion.Events;

/// <summary>
/// 进程内事件总线的默认实现
/// </summary>
/// <remarks>
/// 订阅按插件归属分组，插件卸载或禁用时成组清理。
/// 一个处理器出错不影响其他处理器，每个处理器都有执行限时。
/// 有序发布时同一分区键串行，不同分区键并行。
/// </remarks>
internal sealed partial class FurionEventBus : IFurionEventBus
{
    /// <summary>
    /// 分区键分隔符
    /// </summary>
    private const char PartitionSeparator = '\u001f';

    /// <summary>
    /// 分区挂载尝试次数上限
    /// </summary>
    private const int PartitionAttachAttempts = 3;

    /// <summary>
    /// 事件类型到记录级别的弱键缓存
    /// </summary>
    /// <remarks>
    /// 键为弱引用，插件程序集卸载后条目可被回收。
    /// </remarks>
    private static readonly ConditionalWeakTable<Type, EventLevelHolder> s_eventLevels = new();

    /// <summary>
    /// 载荷程序集到是否可序列化的弱键缓存
    /// </summary>
    /// <remarks>
    /// 键为弱引用，插件程序集卸载后条目可被回收。
    /// </remarks>
    private static readonly ConditionalWeakTable<Assembly, PayloadAssemblyHolder> s_payloadAssemblies = new();

    /// <summary>
    /// 取消插件订阅的等待上限
    /// </summary>
    private static readonly TimeSpan s_ownershipCancelTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionEventBus> _logger;

    /// <summary>
    /// 租户上下文
    /// </summary>
    private readonly IFurionTenant _tenant;

    /// <summary>
    /// 事件总线选项
    /// </summary>
    private readonly FurionEventOptions _options;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 最近事件缓冲
    /// </summary>
    private readonly FurionEventBuffer? _eventBuffer;

    /// <summary>
    /// 按事件类型分组的订阅快照
    /// </summary>
    /// <remarks>
    /// 快照在发布与读取前按需重建，登记期只追加列表。
    /// </remarks>
    private volatile Dictionary<Type, FurionEventSubscription[]> _subscriptions = [];

    /// <summary>
    /// 订阅登记与清理同步锁
    /// </summary>
    private readonly Lock _registrySync = new();

    /// <summary>
    /// 登记期按事件类型分组的订阅列表
    /// </summary>
    private readonly Dictionary<Type, List<FurionEventSubscription>> _registered = new();

    /// <summary>
    /// 登记期的全部事件订阅列表
    /// </summary>
    private readonly List<FurionEventSubscription> _registeredAll = [];

    /// <summary>
    /// 快照是否需要重建，0 干净，1 脏
    /// </summary>
    private int _snapshotDirty;

    /// <summary>
    /// 全部事件订阅快照
    /// </summary>
    private volatile FurionEventSubscription[] _all = [];

    /// <summary>
    /// 按归属插件持有的取消源
    /// </summary>
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _ownership = new(StringComparer.Ordinal);

    /// <summary>
    /// 按分区键分组的投递队列
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionEventPartition> _partitions = new(StringComparer.Ordinal);

    /// <summary>
    /// 按插件分组的投递计数
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionEventCounters> _counters = new(StringComparer.Ordinal);

    /// <summary>
    /// 订阅标识序列
    /// </summary>
    private int _sequence;

    /// <summary>
    /// 观测采集采样序号
    /// </summary>
    private long _captureSequence;

    /// <summary>
    /// 当前有序投递所在的分区键
    /// </summary>
    /// <remarks>
    /// 处理器内对同一分区再次有序发布会被拒绝。
    /// </remarks>
    private readonly AsyncLocal<HashSet<string>?> _currentOrderingPartitions = new();

    /// <summary>
    /// 当前调用链的事件发布深度
    /// </summary>
    private readonly AsyncLocal<int> _publishDepth = new();

    /// <summary>
    /// 初始化事件总线
    /// </summary>
    /// <param name="logger">日志记录器</param>
    /// <param name="tenant">租户上下文，空时使用独立上下文，默认空</param>
    /// <param name="options">事件总线选项，空时使用默认选项，默认空</param>
    /// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
    /// <param name="eventBuffer">最近事件缓冲，空时不记录观测事件，默认空</param>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    public FurionEventBus(ILogger<FurionEventBus> logger, IFurionTenant? tenant = null, FurionEventOptions? options = null, TimeProvider? timeProvider = null, FurionEventBuffer? eventBuffer = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _tenant = tenant ?? new FurionTenant();
        _options = options ?? new FurionEventOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _eventBuffer = eventBuffer;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">事件处理器为空时抛出</exception>
    public IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null)
    {
        if (ownerPluginId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ownerPluginId);
        }

        return SubscribeCore(handler, ownerPluginId);
    }

    /// <summary>
    /// 按插件归属订阅事件并记录处理器程序集
    /// </summary>
    /// <remarks>
    /// 宿主代插件登记订阅时使用。
    /// </remarks>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="handler">事件处理器</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="ownerAssembly">处理器归属的程序集</param>
    /// <param name="tenantId">订阅归属租户，空表示宿主域，默认空</param>
    /// <returns>取消订阅句柄</returns>
    /// <exception cref="ArgumentNullException">处理器或归属程序集为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal IDisposable SubscribeForPlugin<T>(Func<T, CancellationToken, Task> handler, string pluginId, Assembly ownerAssembly, string? tenantId = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(ownerAssembly);

        FurionEventSubscription subscription;
        lock (_registrySync)
        {
            subscription = CreateSubscription((payload, cancellationToken) => handler((T)payload, cancellationToken), pluginId, false, ownerAssembly, tenantId);
            Register(typeof(T), subscription);
        }

        return new FurionEventUnsubscriber(this, typeof(T), subscription);
    }

    /// <summary>
    /// 按归属标识订阅事件
    /// </summary>
    /// <remarks>
    /// 插件卸载或禁用时取消这个插件的全部订阅。
    /// </remarks>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="handler">事件处理器</param>
    /// <param name="pluginId">归属插件标识，空表示不绑定归属</param>
    /// <returns>取消订阅句柄</returns>
    /// <exception cref="ArgumentNullException">事件处理器为空时抛出</exception>
    internal IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler, string? pluginId)
    {
        ArgumentNullException.ThrowIfNull(handler);
        FurionEventSubscription subscription;
        lock (_registrySync)
        {
            subscription = CreateSubscription((payload, cancellationToken) => handler((T)payload, cancellationToken), pluginId, false, handler.Method.DeclaringType?.Assembly, _tenant.TenantId);
            Register(typeof(T), subscription);
        }

        return new FurionEventUnsubscriber(this, typeof(T), subscription);
    }

    /// <summary>
    /// 订阅全部事件
    /// </summary>
    /// <remarks>
    /// 处理器异常与其他订阅者隔离。
    /// </remarks>
    /// <param name="handler">事件处理器，入参为事件负载</param>
    /// <param name="pluginId">归属插件标识，默认空</param>
    /// <returns>取消订阅句柄</returns>
    /// <exception cref="ArgumentNullException">事件处理器为空时抛出</exception>
    internal IDisposable SubscribeAll(Func<object, CancellationToken, Task> handler, string? pluginId = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        FurionEventSubscription subscription;
        lock (_registrySync)
        {
            subscription = CreateSubscription(handler, pluginId, true, handler.Method.DeclaringType?.Assembly, _tenant.TenantId);
            Register(null, subscription);
        }

        return new FurionEventUnsubscriber(this, null, subscription);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">事件负载为空时抛出</exception>
    public Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return PublishFromAsync(typeof(T), payload, null, null, FurionDefaults.BrainId, cancellationToken: cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识或事件负载为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(payload);
        return PublishFromAsync(typeof(T), payload, pluginId, null, FurionDefaults.BrainId, cancellationToken: cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">定向目标或事件负载为空时抛出</exception>
    public Task PublishToTargetAsync<T>(FurionEventTarget target, T payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(payload);
        return PublishFromAsync(typeof(T), payload, target.PluginId, target.TenantId, FurionDefaults.BrainId, cancellationToken: cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">分区键或事件负载为空时抛出</exception>
    public Task PublishOrderedAsync<T>(T payload, string partitionKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return PublishOrderedFromAsync(typeof(T), payload, partitionKey, FurionDefaults.BrainId, cancellationToken);
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionEventSubscriptionSnapshot> GetSubscriptions(FurionEventSubscriptionQuery? query = null)
    {
        EnsureSnapshots();
        var results = new List<FurionEventSubscriptionSnapshot>();
        foreach (var (type, list) in _subscriptions)
        {
            if (query?.EventType is { Length: > 0 } filter
                && !string.Equals(type.FullName ?? type.Name, filter, StringComparison.Ordinal))
            {
                continue;
            }

            Collect(results, list, type.FullName ?? type.Name, query);
        }

        Collect(results, _all, "*", query);

        return [.. results.OrderBy(static info => info.SubscribedAtUtc).ThenBy(static info => info.SubscriptionId, StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public FurionEventDeliveryStatistics GetDeliveryStatistics(string? pluginId = null)
    {
        if (pluginId is not null)
        {
            return BuildStatistics(pluginId);
        }

        long published = 0, delivered = 0, failed = 0, canceled = 0;
        foreach (var counters in _counters.Values)
        {
            published += Interlocked.Read(ref counters.Published);
            delivered += Interlocked.Read(ref counters.Delivered);
            failed += Interlocked.Read(ref counters.Failed);
            canceled += Interlocked.Read(ref counters.Canceled);
        }

        return new FurionEventDeliveryStatistics(published, delivered, failed, canceled, HandlerCount(null), _partitions.Count);
    }

    /// <summary>
    /// 清理插件全部订阅
    /// </summary>
    /// <remarks>
    /// 等待有界，超时后转后台继续，不阻塞调用线程。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal async Task RemoveAllAsync(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        CancellationTokenSource? cancellation = null;
        lock (_registrySync)
        {
            if (_ownership.TryRemove(pluginId, out var ownership))
            {
                cancellation = ownership;
            }

            _registeredAll.RemoveAll(subscription => string.Equals(subscription.PluginId, pluginId, StringComparison.Ordinal));
            var emptyTypes = new List<Type>();
            foreach (var (type, list) in _registered)
            {
                list.RemoveAll(subscription => string.Equals(subscription.PluginId, pluginId, StringComparison.Ordinal));
                if (list.Count == 0)
                {
                    emptyTypes.Add(type);
                }
            }

            foreach (var type in emptyTypes)
            {
                _registered.Remove(type);
            }

            Volatile.Write(ref _snapshotDirty, 1);
            EnsureSnapshots();
        }

        if (cancellation is not null)
        {
            Task cancel;
            using (ExecutionContext.SuppressFlow())
            {
                cancel = Task.Run(cancellation.Cancel, CancellationToken.None);
            }

            try
            {
                await cancel.WaitAsync(s_ownershipCancelTimeout, CancellationToken.None).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _logger.LogWarning("Canceling the event subscriptions of plugin {PluginId} did not finish within {Timeout}; the subscriptions were detached and the cancellation continues in the background.", pluginId, s_ownershipCancelTimeout);
                _ = cancel.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Canceling the event subscriptions of plugin {PluginId} failed; subscriptions were already detached.", pluginId);
            }
        }

        foreach (var (key, partition) in _partitions)
        {
            if (string.Equals(partition.PluginId, pluginId, StringComparison.Ordinal))
            {
                _partitions.TryRemove(key, out _);
            }
        }

        _counters.TryRemove(pluginId, out _);
    }

    /// <summary>
    /// 统计订阅数
    /// </summary>
    /// <param name="type">事件类型，空统计全部，默认空</param>
    /// <returns>订阅数</returns>
    internal int SubscriptionCount(Type? type = null)
    {
        EnsureSnapshots();
        if (type is not null)
        {
            return _subscriptions.TryGetValue(type, out var list) ? list.Length : 0;
        }

        var count = 0;
        foreach (var (_, list) in _subscriptions)
        {
            count += list.Length;
        }

        return count;
    }

    /// <summary>
    /// 全部事件订阅数
    /// </summary>
    internal int AllSubscriptionCount
    {
        get
        {
            EnsureSnapshots();
            return _all.Length;
        }
    }

    /// <summary>
    /// 统计指定插件仍登记的事件订阅数
    /// </summary>
    /// <remarks>
    /// 卸载并注销登记后应为零，供卸载残留诊断读取。
    /// 处理器无法归属到程序集时按命中计。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assemblyFilter">程序集归属谓词，空表示不过滤，默认空</param>
    /// <returns>仍登记的订阅数</returns>
    internal int CountPluginSubscriptions(string pluginId, Func<Assembly, bool>? assemblyFilter = null)
    {
        EnsureSnapshots();
        var count = _all.Count(subscription => SubscriptionMatches(subscription, pluginId, assemblyFilter));
        foreach (var (_, list) in _subscriptions)
        {
            count += list.Count(subscription => SubscriptionMatches(subscription, pluginId, assemblyFilter));
        }

        return count;
    }

    /// <summary>
    /// 判断订阅是否归属指定插件并命中程序集谓词
    /// </summary>
    /// <param name="subscription">事件订阅</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assemblyFilter">程序集归属谓词，空表示不过滤</param>
    /// <returns>归属且命中返回真</returns>
    private static bool SubscriptionMatches(FurionEventSubscription subscription, string pluginId, Func<Assembly, bool>? assemblyFilter) =>
        string.Equals(subscription.PluginId, pluginId, StringComparison.Ordinal)
        && (assemblyFilter is null
            || (subscription.OwnerAssembly ?? subscription.Handler.Method.DeclaringType?.Assembly) is not { } assembly
            || assemblyFilter(assembly));

    /// <summary>
    /// 按归属发布事件
    /// </summary>
    /// <param name="eventType">事件类型</param>
    /// <param name="payload">事件负载</param>
    /// <param name="targetPluginId">目标插件标识，空表示广播</param>
    /// <param name="targetTenantId">目标租户标识，空表示按发布方租户</param>
    /// <param name="publisherPluginId">归属发布方插件标识</param>
    /// <param name="propagateSubscriberCancellation">订阅方取消是否传播，默认假</param>
    /// <param name="concurrent">是否并行投递匹配的订阅者，默认真</param>
    /// <param name="orderingPartitionKey">有序投递分区键，无序发布为空，默认空</param>
    /// <param name="orderingChain">调用链上已在投递的有序分区键，默认空表示无序发布</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">事件类型或事件负载为空时抛出</exception>
    /// <exception cref="FurionEventException">宿主专属事件被非宿主发布、发布深度超限时抛出</exception>
    internal async Task PublishFromAsync(Type eventType, object payload, string? targetPluginId, string? targetTenantId, string publisherPluginId, bool propagateSubscriberCancellation = false, bool concurrent = true, string? orderingPartitionKey = null, IReadOnlySet<string>? orderingChain = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        ArgumentNullException.ThrowIfNull(payload);
        if (payload is IFurionHostOnlyEvent
            && !string.Equals(publisherPluginId, FurionDefaults.BrainId, StringComparison.Ordinal))
        {
            throw FurionEventException.HostOnlyPublisher(eventType.FullName ?? eventType.Name, publisherPluginId);
        }

        Interlocked.Increment(ref Counters(publisherPluginId).Published);
        FurionMetrics.EventPublished.Add(1);
        EnsureSnapshots();
        if (!_subscriptions.ContainsKey(eventType) && _all.Length == 0 && payload is not IFurionObservableEvent)
        {
            return;
        }

        var depth = _publishDepth.Value + 1;
        if (depth > _options.MaxPublishDepth)
        {
            throw FurionEventException.PublishDepthExceeded(eventType.FullName ?? eventType.Name, _options.MaxPublishDepth);
        }

        _publishDepth.Value = depth;
        var delivery = PublishCoreAsync(eventType, payload, targetPluginId, targetTenantId, _tenant.TenantId, publisherPluginId, propagateSubscriberCancellation, concurrent, orderingPartitionKey, orderingChain, cancellationToken);
        if (delivery.IsCompletedSuccessfully)
        {
            _publishDepth.Value = depth - 1;
            return;
        }

        await AwaitDeliveryAndRestoreDepthAsync(delivery, depth).ConfigureAwait(false);
    }

    /// <summary>
    /// 等待投递完成并还原发布深度
    /// </summary>
    /// <param name="delivery">投递任务</param>
    /// <param name="depth">本次发布深度</param>
    private async Task AwaitDeliveryAndRestoreDepthAsync(Task delivery, int depth)
    {
        try
        {
            await delivery.ConfigureAwait(false);
        }
        finally
        {
            _publishDepth.Value = depth - 1;
        }
    }

    /// <summary>
    /// 按分区有序发布事件
    /// </summary>
    /// <param name="eventType">事件类型</param>
    /// <param name="payload">事件负载</param>
    /// <param name="partitionKey">分区键</param>
    /// <param name="publisherPluginId">归属发布方插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">分区键为空时抛出</exception>
    /// <exception cref="ArgumentException">分区键为空或只含空白时抛出</exception>
    /// <exception cref="FurionEventException">分区重入、分区队列满或发布深度超限时抛出</exception>
    /// <exception cref="OperationCanceledException">发布令牌取消或订阅方取消时抛出</exception>
    internal async Task PublishOrderedFromAsync(Type eventType, object payload, string partitionKey, string publisherPluginId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        var key = publisherPluginId + PartitionSeparator + partitionKey;
        if (_currentOrderingPartitions.Value?.Contains(key) == true)
        {
            throw FurionEventException.PartitionReentrant(partitionKey);
        }

        for (var attempt = 1; ; attempt++)
        {
            var partition = _partitions.GetOrAdd(key, _ => new FurionEventPartition(partitionKey, publisherPluginId, _options.MaxPartitionQueueDepth));
            var inheritedChain = _currentOrderingPartitions.Value;
            if (partition.TryEnqueue(ct => PublishFromAsync(eventType, payload, null, null, publisherPluginId, propagateSubscriberCancellation: true, concurrent: false, orderingPartitionKey: key, orderingChain: inheritedChain, ct), out var delivery, cancellationToken))
            {
                try
                {
                    await delivery;
                }
                finally
                {
                    Retire(key, partition);
                }

                return;
            }

            _partitions.TryRemove(new KeyValuePair<string, FurionEventPartition>(key, partition));
            if (attempt >= PartitionAttachAttempts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw FurionEventException.PartitionFull(partitionKey, _options.MaxPartitionQueueDepth);
            }
        }
    }

    /// <summary>
    /// 记录一条观测事件到最近事件缓冲
    /// </summary>
    /// <remarks>
    /// 观测缓冲只存 JSON 文本，不持有插件负载对象。
    /// 只有大脑与 .NET 平台程序集的载荷才序列化，其余只记类型名。
    /// 序列化失败不影响发布路径。
    /// </remarks>
    /// <param name="eventType">事件类型</param>
    /// <param name="payload">事件负载</param>
    /// <param name="publisherPluginId">归属插件标识</param>
    /// <param name="level">事件级别</param>
    /// <param name="message">可读描述，空时用类型名</param>
    /// <param name="targetPluginId">本次记录指向的插件标识，空时取负载归属，默认空</param>
    private void RecordEvent(Type eventType, object payload, string? publisherPluginId, LogLevel level, string? message, string? targetPluginId = null)
    {
        var buffer = _eventBuffer;
        if (buffer is null || !buffer.CaptureEnabled)
        {
            return;
        }

        if (level < LogLevel.Warning)
        {
            var sampleRate = _options.CaptureSampleRate;
            switch (sampleRate)
            {
                case <= 0:
                case < 1 when ((Interlocked.Increment(ref _captureSequence) - 1) % 1000) >= sampleRate * 1000:
                    return;
            }
        }

        var payloadType = payload.GetType();
        var pluginPayload = !IsHostOrFrameworkPayload(payloadType);
        var data = pluginPayload
            ? "{\"payloadType\":\"" + payloadType.FullName + "\"}"
            : FurionEventBuffer.SerializePayload(payload);
        var attribution = IsPluginAssembly(payloadType) ? null : payload as IFurionEventAttribution;
        buffer.Append(new FurionEventRecord(
            Guid.NewGuid(),
            _timeProvider.GetUtcNow(),
            publisherPluginId,
            eventType.FullName ?? eventType.Name,
            level,
            string.IsNullOrEmpty(message) ? eventType.Name : message,
            data,
            targetPluginId ?? attribution?.TargetPluginId,
            attribution?.Outcome,
            attribution?.DurationMs,
            attribution?.ErrorCode,
            attribution?.CorrelationId,
            attribution?.Stage,
            attribution?.TenantId));
    }

    /// <summary>
    /// 读取事件类型的记录级别
    /// </summary>
    /// <remarks>
    /// 未声明时按 <see cref="LogLevel.Information" /> 记录。
    /// </remarks>
    /// <param name="eventType">事件类型</param>
    /// <returns>事件级别</returns>
    private static LogLevel ResolveEventLevel(Type eventType) =>
        s_eventLevels.GetValue(eventType, static type => new EventLevelHolder(type.GetCustomAttribute<FurionEventLogLevelAttribute>(inherit: false)?.Level ?? LogLevel.Information)).Level;

    /// <summary>
    /// 事件记录级别持有者
    /// </summary>
    /// <param name="Level">事件级别</param>
    private sealed record EventLevelHolder(LogLevel Level);

    /// <summary>
    /// 载荷程序集归属持有者
    /// </summary>
    /// <param name="Serializable">载荷是否来自大脑或 .NET 平台程序集</param>
    private sealed record PayloadAssemblyHolder(bool Serializable);

    /// <summary>
    /// 判断载荷是否来自可回收插件装载上下文
    /// </summary>
    /// <param name="payloadType">载荷类型</param>
    /// <returns>来自可回收插件装载上下文返回真</returns>
    private static bool IsPluginAssembly(Type payloadType) =>
        AssemblyLoadContext.GetLoadContext(payloadType.Assembly) is { IsCollectible: true };

    /// <summary>
    /// 判断载荷是否来自大脑或平台程序集
    /// </summary>
    /// <remarks>
    /// 共享契约与插件载荷只记类型名。
    /// </remarks>
    /// <param name="payloadType">载荷类型</param>
    /// <returns>来自大脑或 .NET 平台程序集返回真</returns>
    private static bool IsHostOrFrameworkPayload(Type payloadType) =>
        s_payloadAssemblies.GetValue(payloadType.Assembly,
            static assembly => new PayloadAssemblyHolder(ResolvePayloadAssembly(assembly))).Serializable;

    /// <summary>
    /// 判断程序集是否大脑或 .NET 平台
    /// </summary>
    /// <param name="assembly">载荷程序集</param>
    /// <returns>大脑或 .NET 平台程序集返回真</returns>
    private static bool ResolvePayloadAssembly(Assembly assembly)
    {
        if (assembly == typeof(FurionEventBus).Assembly)
        {
            return true;
        }

        var name = assembly.GetName().Name;
        return name is not null &&
               (name.Equals("System", StringComparison.Ordinal) ||
                name.StartsWith("System.", StringComparison.Ordinal) ||
                name.Equals("Microsoft", StringComparison.Ordinal) ||
                name.StartsWith("Microsoft.", StringComparison.Ordinal));
    }

    /// <summary>
    /// 订阅标识前缀
    /// </summary>
    private const string SubscriptionIdPrefix = "sub-";

    /// <summary>
    /// 创建订阅条目
    /// </summary>
    /// <param name="handler">处理器</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="allEvents">是否为全部事件订阅</param>
    /// <param name="ownerAssembly">登记侧程序集，空时取处理器所在程序集，默认空</param>
    /// <param name="tenantId">订阅归属租户，空表示宿主域，默认空</param>
    /// <returns>订阅条目</returns>
    private FurionEventSubscription CreateSubscription(Func<object, CancellationToken, Task> handler, string? pluginId, bool allEvents, Assembly? ownerAssembly = null, string? tenantId = null)
    {
        var owner = OwnerOf(pluginId);
        var cancellation = _ownership.GetOrAdd(owner, static _ => new CancellationTokenSource());
        _ = Counters(owner);
        return new FurionEventSubscription(SubscriptionIdPrefix + Interlocked.Increment(ref _sequence).ToString(CultureInfo.InvariantCulture), handler, pluginId, tenantId, allEvents, _timeProvider.GetUtcNow(), ownerAssembly ?? handler.Method.DeclaringType?.Assembly, cancellation.Token);
    }

    /// <summary>
    /// 登记一条订阅
    /// </summary>
    /// <remarks>
    /// 登记期只追加列表并标记快照待重建。
    /// </remarks>
    /// <param name="type">事件类型，空表示全部事件订阅</param>
    /// <param name="subscription">新订阅</param>
    private void Register(Type? type, FurionEventSubscription subscription)
    {
        lock (_registrySync)
        {
            if (type is null)
            {
                _registeredAll.Add(subscription);
            }
            else
            {
                if (!_registered.TryGetValue(type, out var list))
                {
                    list = [];
                    _registered[type] = list;
                }

                list.Add(subscription);
            }

            Volatile.Write(ref _snapshotDirty, 1);
        }
    }

    /// <summary>
    /// 按需重建订阅快照
    /// </summary>
    /// <remarks>
    /// 重建后发布与读取看到同一份快照。
    /// </remarks>
    private void EnsureSnapshots()
    {
        if (Volatile.Read(ref _snapshotDirty) == 0)
        {
            return;
        }

        lock (_registrySync)
        {
            if (Volatile.Read(ref _snapshotDirty) == 0)
            {
                return;
            }

            var map = new Dictionary<Type, FurionEventSubscription[]>(_registered.Count);
            foreach (var (type, list) in _registered)
            {
                if (list.Count > 0)
                {
                    map[type] = [.. list];
                }
            }

            _subscriptions = map;
            _all = [.. _registeredAll];
            Volatile.Write(ref _snapshotDirty, 0);
        }
    }

    /// <summary>
    /// 退休分区
    /// </summary>
    /// <param name="key">分区表键</param>
    /// <param name="partition">分区</param>
    private void Retire(string key, FurionEventPartition partition)
    {
        if (partition.TryRetire())
        {
            _partitions.TryRemove(new KeyValuePair<string, FurionEventPartition>(key, partition));
        }
    }

    /// <summary>
    /// 收集订阅条目
    /// </summary>
    /// <param name="results">结果集合</param>
    /// <param name="list">订阅清单</param>
    /// <param name="eventType">事件类型全名</param>
    /// <param name="query">查询过滤</param>
    private static void Collect(List<FurionEventSubscriptionSnapshot> results, IReadOnlyList<FurionEventSubscription> list, string eventType, FurionEventSubscriptionQuery? query)
    {
        foreach (var subscription in list)
        {
            if (query?.PluginId is { } pluginId && !string.Equals(subscription.PluginId, pluginId, StringComparison.Ordinal))
            {
                continue;
            }

            if (query?.TenantId is { } tenantId && !string.Equals(subscription.TenantId, tenantId, StringComparison.Ordinal))
            {
                continue;
            }

            results.Add(new FurionEventSubscriptionSnapshot(subscription.Id, eventType, subscription.PluginId, subscription.TenantId, subscription.AllEvents, subscription.SubscribedAtUtc));
        }
    }

    /// <summary>
    /// 组装插件统计
    /// </summary>
    /// <remarks>
    /// 未产生过投递的标识，发布、投递、失败与取消计数返回零。
    /// 处理器数与分区数照常统计，不新建条目。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>投递统计</returns>
    private FurionEventDeliveryStatistics BuildStatistics(string pluginId)
    {
        if (!_counters.TryGetValue(pluginId, out var counters))
        {
            return new FurionEventDeliveryStatistics(
                0,
                0,
                0,
                0,
                HandlerCount(pluginId),
                _partitions.Values.Count(partition => string.Equals(partition.PluginId, pluginId, StringComparison.Ordinal)));
        }

        return new FurionEventDeliveryStatistics(
            Interlocked.Read(ref counters.Published),
            Interlocked.Read(ref counters.Delivered),
            Interlocked.Read(ref counters.Failed),
            Interlocked.Read(ref counters.Canceled),
            HandlerCount(pluginId),
            _partitions.Values.Count(partition => string.Equals(partition.PluginId, pluginId, StringComparison.Ordinal)));
    }

    /// <summary>
    /// 统计处理器数量
    /// </summary>
    /// <param name="pluginId">插件标识，空返回全量</param>
    /// <returns>处理器数量</returns>
    private int HandlerCount(string? pluginId)
    {
        EnsureSnapshots();
        var count = 0;
        foreach (var (_, list) in _subscriptions)
        {
            count += list.Count(subscription => pluginId is null || string.Equals(OwnerOf(subscription.PluginId), pluginId, StringComparison.Ordinal));
        }

        count += _all.Count(subscription => pluginId is null || string.Equals(OwnerOf(subscription.PluginId), pluginId, StringComparison.Ordinal));

        return count;
    }

    /// <summary>
    /// 取插件投递计数，没有时新建
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>投递计数</returns>
    private FurionEventCounters Counters(string pluginId) => _counters.GetOrAdd(pluginId, static _ => new FurionEventCounters());

    /// <summary>
    /// 解析归属键
    /// </summary>
    /// <remarks>
    /// 没有归属的订阅归到大脑。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>归属键</returns>
    private static string OwnerOf(string? pluginId) => pluginId ?? FurionDefaults.BrainId;

    /// <summary>
    /// 取消订阅句柄
    /// </summary>
    /// <remarks>
    /// 只取消这一条订阅，不影响同类型其他订阅。
    /// 重复释放不报错。
    /// </remarks>
    /// <param name="eventBus">事件总线</param>
    /// <param name="type">事件类型，空表示全部事件订阅</param>
    /// <param name="subscription">订阅条目</param>
    private sealed class FurionEventUnsubscriber(FurionEventBus eventBus, Type? type, FurionEventSubscription subscription) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => eventBus.Unsubscribe(type, subscription);
    }

    /// <summary>
    /// 一条事件订阅
    /// </summary>
    /// <remarks>
    /// 归属取消令牌来自所属插件，插件卸载或禁用时订阅一起取消。
    /// </remarks>
    /// <param name="Id">订阅标识</param>
    /// <param name="Handler">处理器</param>
    /// <param name="PluginId">归属插件标识，空表示宿主自建订阅</param>
    /// <param name="TenantId">归属租户标识，空表示宿主域</param>
    /// <param name="AllEvents">是否为全部事件订阅</param>
    /// <param name="SubscribedAtUtc">订阅登记时刻</param>
    /// <param name="OwnerAssembly">登记订阅那一侧的程序集，卸载后判断订阅是否残留</param>
    /// <param name="Ownership">归属取消令牌</param>
    private sealed record FurionEventSubscription(string Id, Func<object, CancellationToken, Task> Handler, string? PluginId, string? TenantId, bool AllEvents, DateTimeOffset SubscribedAtUtc, Assembly? OwnerAssembly, CancellationToken Ownership);

    /// <summary>
    /// 单个插件的投递计数
    /// </summary>
    /// <remarks>
    /// 字段用原子操作增减，可并发更新。
    /// 插件卸载时整组移除。
    /// </remarks>
    private sealed class FurionEventCounters
    {
        /// <summary>
        /// 发布数
        /// </summary>
        public long Published;

        /// <summary>
        /// 成功投递数
        /// </summary>
        public long Delivered;

        /// <summary>
        /// 失败投递数
        /// </summary>
        public long Failed;

        /// <summary>
        /// 取消数
        /// </summary>
        public long Canceled;
    }

    /// <summary>
    /// 移除订阅
    /// </summary>
    /// <param name="type">事件类型，空表示全部事件订阅</param>
    /// <param name="subscription">订阅条目</param>
    private void Unsubscribe(Type? type, FurionEventSubscription subscription)
    {
        lock (_registrySync)
        {
            if (type is null)
            {
                _ = _registeredAll.Remove(subscription);
            }
            else if (_registered.TryGetValue(type, out var list))
            {
                _ = list.Remove(subscription);
                if (list.Count == 0)
                {
                    _registered.Remove(type);
                }
            }

            Volatile.Write(ref _snapshotDirty, 1);
            EnsureSnapshots();
        }
    }
}
