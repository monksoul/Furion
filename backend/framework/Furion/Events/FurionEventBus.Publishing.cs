// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 事件总线的投递实现
/// </summary>
internal sealed partial class FurionEventBus
{
    /// <summary>
    /// 按过滤条件投递事件
    /// </summary>
    /// <remarks>
    /// 并行投递时单个订阅者挂死只占自己的限时。
    /// 有序分区串行投递，同分区事件按到达顺序处理。
    /// 无匹配订阅的普通事件不写观测缓冲，可观测事件无订阅者也按采样率采集。
    /// </remarks>
    /// <param name="eventType">事件类型</param>
    /// <param name="payload">事件负载</param>
    /// <param name="targetPluginId">目标插件标识，空表示广播</param>
    /// <param name="targetTenantId">目标租户标识，空表示按发布方租户</param>
    /// <param name="publishTenantId">发布方租户标识</param>
    /// <param name="publisherPluginId">归属发布方插件标识</param>
    /// <param name="propagateSubscriberCancellation">订阅方取消是否传播，默认假</param>
    /// <param name="concurrent">是否并行投递匹配的订阅者，默认真</param>
    /// <param name="orderingPartitionKey">有序投递分区键，无序发布为空，默认空</param>
    /// <param name="orderingChain">调用链上已在投递的有序分区键，默认空表示无序发布</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task PublishCoreAsync(Type eventType, object payload, string? targetPluginId, string? targetTenantId, string? publishTenantId, string? publisherPluginId, bool propagateSubscriberCancellation = false, bool concurrent = true, string? orderingPartitionKey = null, IReadOnlySet<string>? orderingChain = null, CancellationToken cancellationToken = default)
    {
        EnsureSnapshots();
        var tenantId = targetTenantId ?? publishTenantId;
        var typed = _subscriptions.TryGetValue(eventType, out var snapshot) ? snapshot : [];
        var all = _all;

        if (typed.Length == 0 && all.Length == 0 && payload is not IFurionObservableEvent)
        {
            return;
        }

        FurionEventSubscription? single = null;
        List<FurionEventSubscription>? matched = null;
        foreach (var subscription in typed)
        {
            if (Matches(subscription, targetPluginId, tenantId))
            {
                if (matched is not null)
                {
                    matched.Add(subscription);
                }
                else if (single is not null)
                {
                    matched = [single, subscription];
                    single = null;
                }
                else
                {
                    single = subscription;
                }
            }
        }

        foreach (var subscription in all)
        {
            if (Matches(subscription, targetPluginId, tenantId))
            {
                if (matched is not null)
                {
                    matched.Add(subscription);
                }
                else if (single is not null)
                {
                    matched = [single, subscription];
                    single = null;
                }
                else
                {
                    single = subscription;
                }
            }
        }

        var matchCount = matched?.Count ?? (single is not null ? 1 : 0);

        if (matchCount == 0 && payload is not IFurionObservableEvent)
        {
            return;
        }

        RecordEvent(eventType, payload, publisherPluginId, ResolveEventLevel(eventType), null);

        if (concurrent)
        {
            if (matched is null)
            {
                if (single is not null)
                {
                    await InvokeSafelyAsync(single, payload, propagateSubscriberCancellation, publisherPluginId,
                        orderingPartitionKey, orderingChain, cancellationToken);
                }

                return;
            }

            var limit = Math.Max(1, _options.MaxConcurrentHandlers);
            var deliveries = new List<Task>(Math.Min(matched.Count, limit));
            foreach (var subscription in matched)
            {
                deliveries.Add(InvokeSafelyAsync(subscription, payload, propagateSubscriberCancellation, publisherPluginId, orderingPartitionKey, orderingChain, cancellationToken));
                if (deliveries.Count >= limit)
                {
                    await Task.WhenAll(deliveries);
                    deliveries.Clear();
                }
            }

            if (deliveries.Count > 0)
            {
                await Task.WhenAll(deliveries);
            }

            return;
        }

        if (matched is null)
        {
            if (single is not null)
            {
                await InvokeSafelyAsync(single, payload, propagateSubscriberCancellation, publisherPluginId,
                    orderingPartitionKey, orderingChain, cancellationToken);
            }

            return;
        }

        foreach (var subscription in matched)
        {
            await InvokeSafelyAsync(subscription, payload, propagateSubscriberCancellation, publisherPluginId, orderingPartitionKey, orderingChain, cancellationToken);
        }
    }

    /// <summary>
    /// 判断订阅是否命中投递条件
    /// </summary>
    /// <remarks>
    /// 插件维度精确匹配，宿主域订阅接收全部租户事件，租户订阅只接收本租户事件。
    /// </remarks>
    /// <param name="subscription">订阅条目</param>
    /// <param name="targetPluginId">目标插件标识，空表示广播</param>
    /// <param name="tenantId">生效租户标识</param>
    /// <returns>命中时返回真</returns>
    private static bool Matches(FurionEventSubscription subscription, string? targetPluginId, string? tenantId) =>
        (targetPluginId is null || string.Equals(subscription.PluginId, targetPluginId, StringComparison.Ordinal))
        && (subscription.TenantId is null || string.Equals(subscription.TenantId, tenantId, StringComparison.Ordinal));

    /// <summary>
    /// 隔离执行单个处理器
    /// </summary>
    /// <remarks>
    /// 处理器异常只记录并继续投递其他订阅者。
    /// 归属插件被隔离时跳过投递。
    /// </remarks>
    /// <param name="subscription">事件订阅</param>
    /// <param name="payload">事件负载</param>
    /// <param name="propagateSubscriberCancellation">订阅方取消是否传播</param>
    /// <param name="publisherPluginId">发布方插件标识，失败记录的归属方</param>
    /// <param name="orderingPartitionKey">有序投递分区键，无序发布为空，默认空</param>
    /// <param name="orderingChain">调用链上已在投递的有序分区键，默认空表示无序发布</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="OperationCanceledException">发布方取消，或订阅方取消需要传播时抛出</exception>
    private async Task InvokeSafelyAsync(FurionEventSubscription subscription, object payload, bool propagateSubscriberCancellation, string? publisherPluginId, string? orderingPartitionKey = null, IReadOnlySet<string>? orderingChain = null, CancellationToken cancellationToken = default)
    {
        var owner = OwnerOf(subscription.PluginId);
        _ = _counters.TryGetValue(owner, out var counters);
        if (FurionInvocationTimeoutQuarantine.IsQuarantined(owner))
        {
            if (counters is not null)
            {
                Interlocked.Increment(ref counters.Failed);
            }

            FurionMetrics.EventFailed.Add(1, new KeyValuePair<string, object?>("reason", "plugin_quarantined"));
            if (FurionInvocationTimeoutQuarantine.TryBeginSkipObservation(owner))
            {
                _logger.LogWarning(
                    "Plugin {PluginId} is quarantined because abandoned invocations reached the cap; event deliveries to its handlers are skipped until the host restarts. This notice is logged once; every skipped delivery is counted by the furion.event.failed metric with reason=plugin_quarantined.",
                    owner);
            }

            return;
        }

        var handlerDepth = _publishDepth.Value;
        var ambientTenant = _tenant.Current;
        var tenantScope = _tenant as IFurionTenantScope;
        Func<CancellationToken, Task> depthScopedHandler = orderingPartitionKey is null
            ? async handlerToken =>
            {
                _publishDepth.Value = handlerDepth;
                await subscription.Handler(payload, handlerToken).ConfigureAwait(false);
            }
        : async handlerToken =>
        {
            _publishDepth.Value = handlerDepth;
            var previous = _currentOrderingPartitions.Value;
            var current = orderingChain is null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(orderingChain, StringComparer.Ordinal);
            current.Add(orderingPartitionKey);
            _currentOrderingPartitions.Value = current;
            try
            {
                await subscription.Handler(payload, handlerToken).ConfigureAwait(false);
            }
            finally
            {
                _currentOrderingPartitions.Value = previous;
            }
        };
        var outcome = await FurionPluginWatchdog.RunEventHandlerAsync(
            depthScopedHandler,
            _options.HandlerTimeout,
            owner,
            payload,
            _logger,
            _timeProvider,
            ambientTenant,
            tenantScope,
            subscription.Ownership,
            cancellationToken);

        switch (outcome)
        {
            case FurionEventHandlerOutcome.Delivered:
                if (counters is not null)
                {
                    Interlocked.Increment(ref counters.Delivered);
                }

                FurionMetrics.EventDelivered.Add(1);
                break;
            case FurionEventHandlerOutcome.Canceled:
                if (counters is not null)
                {
                    Interlocked.Increment(ref counters.Canceled);
                }

                FurionMetrics.EventCanceled.Add(1);
                if (cancellationToken.IsCancellationRequested || propagateSubscriberCancellation)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                break;
            case FurionEventHandlerOutcome.Faulted:
            case FurionEventHandlerOutcome.TimedOut:
                if (counters is not null)
                {
                    Interlocked.Increment(ref counters.Failed);
                }

                FurionMetrics.EventFailed.Add(1);
                RecordEvent(payload.GetType(), payload, publisherPluginId, LogLevel.Error, $"Event handler {outcome}", owner);
                break;
        }
    }
}
