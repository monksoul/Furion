// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Events;

/// <summary>
/// 绑定插件归属的事件总线视图
/// </summary>
/// <remarks>
/// 底层是内置事件总线时自动带上归属并只查归属插件，其他总线由底层实现决定。
/// 订阅归本视图所有，释放视图时一并清理。
/// 自报别的插件标识或租户标识时拒绝并写安全审计。
/// </remarks>
internal sealed class FurionOwnedEventBus : IFurionEventBus, IDisposable
{
    /// <summary>
    /// 底层事件总线
    /// </summary>
    private readonly IFurionEventBus _inner;

    /// <summary>
    /// 归属插件标识
    /// </summary>
    private readonly string _ownerPluginId;

    /// <summary>
    /// 当前租户上下文，空表示宿主域作用域
    /// </summary>
    private readonly IFurionTenant? _tenant;

    /// <summary>
    /// 安全审计日志记录器
    /// </summary>
    private readonly ILogger? _securityLogger;

    /// <summary>
    /// 本视图登记的订阅
    /// </summary>
    private readonly List<TrackedSubscription> _subscriptions = [];

    /// <summary>
    /// 订阅登记同步锁
    /// </summary>
    private readonly Lock _subscriptionSync = new();

    /// <summary>
    /// 视图是否已释放
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// 初始化归属绑定事件总线
    /// </summary>
    /// <param name="inner">底层事件总线</param>
    /// <param name="ownerPluginId">归属插件标识</param>
    /// <param name="tenant">当前租户上下文，空表示宿主域作用域，默认空</param>
    /// <param name="securityLogger">安全审计日志记录器，空时只计数，默认空</param>
    /// <exception cref="ArgumentNullException">事件总线或归属插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">归属插件标识为空或只含空白时抛出</exception>
    public FurionOwnedEventBus(IFurionEventBus inner, string ownerPluginId, IFurionTenant? tenant = null, ILogger? securityLogger = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerPluginId);
        _inner = inner;
        _ownerPluginId = ownerPluginId;
        _tenant = tenant;
        _securityLogger = securityLogger;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 只允许为自己登记订阅，点名别的插件时拒绝。
    /// 不填归属即本视图归属的插件。
    /// </remarks>
    /// <exception cref="ArgumentNullException">事件处理器为空时抛出</exception>
    /// <exception cref="ArgumentException">显式传入的归属插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionEventException">归属插件标识与视图归属不一致时抛出</exception>
    /// <exception cref="ObjectDisposedException">总线已释放后调用时抛出</exception>
    public IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null)
    {
        if (ownerPluginId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ownerPluginId);
            VerifyAttribution(ownerPluginId);
        }

        ArgumentNullException.ThrowIfNull(handler);
        lock (_subscriptionSync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var handle = _inner.Subscribe(handler, _ownerPluginId);
            var tracked = new TrackedSubscription(this, handle);
            _subscriptions.Add(tracked);
            return tracked;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">事件负载为空时抛出</exception>
    public Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return _inner is FurionEventBus concrete
            ? concrete.PublishFromAsync(typeof(T), payload, null, null, _ownerPluginId, cancellationToken: cancellationToken)
            : _inner.PublishAsync(payload, cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识或事件负载为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(payload);
        return _inner is FurionEventBus concrete
            ? concrete.PublishFromAsync(typeof(T), payload, pluginId, null, _ownerPluginId, cancellationToken: cancellationToken)
            : _inner.PublishToAsync(pluginId, payload, cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">定向目标或事件负载为空时抛出</exception>
    /// <exception cref="FurionEventException">目标租户超出当前作用域时抛出</exception>
    public Task PublishToTargetAsync<T>(FurionEventTarget target, T payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(payload);
        VerifyTenant(target.TenantId);

        return _inner is FurionEventBus concrete
            ? concrete.PublishFromAsync(typeof(T), payload, target.PluginId, target.TenantId, _ownerPluginId, cancellationToken: cancellationToken)
            : _inner.PublishToTargetAsync(target, payload, cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">事件负载为空时抛出</exception>
    public Task PublishOrderedAsync<T>(T payload, string partitionKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return _inner is FurionEventBus concrete
            ? concrete.PublishOrderedFromAsync(typeof(T), payload, partitionKey, _ownerPluginId, cancellationToken: cancellationToken)
            : _inner.PublishOrderedAsync(payload, partitionKey, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 只返回归属插件且属于当前租户的订阅。
    /// </remarks>
    /// <exception cref="FurionEventException">自报插件标识或租户标识超出自身作用域时抛出</exception>
    /// <exception cref="NotSupportedException">底层事件总线不支持订阅清单时抛出</exception>
    public IReadOnlyList<FurionEventSubscriptionSnapshot> GetSubscriptions(FurionEventSubscriptionQuery? query = null)
    {
        VerifyAttribution(query?.PluginId);
        VerifyTenant(query?.TenantId);
        var tenantId = _tenant?.TenantId;
        var scoped = new FurionEventSubscriptionQuery
        {
            PluginId = _ownerPluginId,
            EventTypeName = query?.EventTypeName,
        };

        return [.. _inner.GetSubscriptions(scoped).Where(info => string.Equals(info.TenantId, tenantId, StringComparison.Ordinal))];
    }

    /// <inheritdoc />
    /// <remarks>
    /// 只统计归属插件自身。
    /// </remarks>
    /// <exception cref="FurionEventException">自报插件标识与归属插件不一致时抛出</exception>
    /// <exception cref="NotSupportedException">底层事件总线不支持投递统计时抛出</exception>
    public FurionEventDeliveryStatistics GetDeliveryStatistics(string? pluginId = null)
    {
        VerifyAttribution(pluginId);
        return _inner.GetDeliveryStatistics(_ownerPluginId);
    }

    /// <summary>
    /// 释放本视图登记的全部订阅
    /// </summary>
    /// <remarks>
    /// 重复调用无副作用。
    /// 释放后不能再订阅。
    /// </remarks>
    public void Dispose()
    {
        TrackedSubscription[] snapshot;
        lock (_subscriptionSync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            snapshot = [.. _subscriptions];
            _subscriptions.Clear();
        }

        foreach (var subscription in snapshot)
        {
            subscription.Dispose();
        }
    }

    /// <summary>
    /// 从登记表移除已释放的订阅
    /// </summary>
    /// <param name="subscription">已释放的订阅</param>
    private void Remove(TrackedSubscription subscription)
    {
        lock (_subscriptionSync)
        {
            _subscriptions.Remove(subscription);
        }
    }

    /// <summary>
    /// 带登记表归属的订阅句柄
    /// </summary>
    /// <param name="owner">登记表所属的归属视图</param>
    /// <param name="inner">底层订阅句柄</param>
    private sealed class TrackedSubscription(FurionOwnedEventBus owner, IDisposable inner) : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        private int _disposed;

        /// <summary>
        /// 释放底层订阅并从登记表移除
        /// </summary>
        /// <remarks>
        /// 重复调用无副作用。
        /// </remarks>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            owner.Remove(this);
            inner.Dispose();
        }
    }

    /// <summary>
    /// 校验自报插件标识
    /// </summary>
    /// <param name="pluginId">自报插件标识</param>
    /// <exception cref="FurionEventException">自报标识与归属插件不一致时抛出</exception>
    private void VerifyAttribution(string? pluginId)
    {
        if (pluginId is null || string.Equals(pluginId, _ownerPluginId, StringComparison.Ordinal))
        {
            return;
        }

        FurionSecurityAudit.Denied(FurionSecurityAudit.AttributionDeniedReason, pluginId, $"owner={_ownerPluginId}", _securityLogger);
        throw FurionEventException.AttributionDenied(pluginId, _ownerPluginId);
    }

    /// <summary>
    /// 校验自报租户标识
    /// </summary>
    /// <param name="tenantId">自报租户标识</param>
    /// <exception cref="FurionEventException">自报租户超出当前作用域时抛出</exception>
    private void VerifyTenant(string? tenantId)
    {
        if (tenantId is null || string.Equals(tenantId, _tenant?.TenantId, StringComparison.Ordinal))
        {
            return;
        }

        FurionSecurityAudit.Denied(FurionSecurityAudit.TenantDeniedReason, _ownerPluginId, $"tenant={tenantId}", _securityLogger);
        throw FurionEventException.TenantDenied(tenantId, _tenant?.TenantId ?? string.Empty);
    }
}
