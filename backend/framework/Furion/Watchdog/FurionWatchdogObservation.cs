// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Watchdog;

/// <summary>
/// 看门狗观测的统一写入入口
/// </summary>
/// <remarks>
/// 未装配观测存储时写入直接返回，不影响限时执行。
/// </remarks>
internal static class FurionWatchdogObservation
{
    /// <summary>
    /// 最近绑定的观测目标
    /// </summary>
    private static volatile FurionWatchdogObservationTarget? s_target;

    /// <summary>
    /// 观测目标栈，支持同进程多宿主各自解绑
    /// </summary>
    private static readonly List<FurionWatchdogObservationTarget> s_targets = [];

    /// <summary>
    /// 观测目标栈同步锁
    /// </summary>
    private static readonly Lock s_targetSync = new();

    /// <summary>
    /// 当前异步流程绑定的观测目标
    /// </summary>
    private static readonly AsyncLocal<FurionWatchdogObservationTarget?> s_ambientTarget = new();

    /// <summary>
    /// 当前观测目标
    /// </summary>
    private static FurionWatchdogObservationTarget? Current => s_ambientTarget.Value ?? s_target;

    /// <summary>
    /// 取本次事件应写入的观测目标集合
    /// </summary>
    /// <remarks>
    /// 请求作用域内只写本宿主的目标，其余场景广播给所有已挂载目标。
    /// </remarks>
    /// <returns>目标集合</returns>
    private static FurionWatchdogObservationTarget[] ResolveTargets()
    {
        var ambient = s_ambientTarget.Value;
        if (ambient is not null)
        {
            return [ambient];
        }

        lock (s_targetSync)
        {
            return s_targets.Count == 0 ? [] : [.. s_targets];
        }
    }

    /// <summary>
    /// 绑定观测目标
    /// </summary>
    /// <remarks>
    /// 返回的句柄只解绑本次绑定，旧宿主停止不清除新宿主的目标。
    /// 请求作用域内写入归属本请求的宿主，未绑定时用最近绑定的目标。
    /// </remarks>
    /// <param name="store">观测存储</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="timeProvider">时钟，默认空，为空时使用系统时钟</param>
    /// <returns>解绑句柄</returns>
    /// <exception cref="ArgumentNullException">观测存储或事件总线为空时抛出</exception>
    public static Handle Attach(IFurionWatchdogMonitorStore store, IFurionEventBus eventBus,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(eventBus);
        var uninstalled = FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, (e, _) =>
        {
            store.Remove(e.PluginId);
            return Task.CompletedTask;
        }, FurionDefaults.BrainId);
        var disabled = FurionOwnedEventSubscription.Subscribe<FurionPluginDisabledEvent>(eventBus, (e, _) =>
        {
            store.Remove(e.PluginId);
            return Task.CompletedTask;
        }, FurionDefaults.BrainId);
        var target = new FurionWatchdogObservationTarget(store, eventBus, timeProvider ?? TimeProvider.System,
            uninstalled, disabled);
        lock (s_targetSync)
        {
            s_targets.Add(target);
            s_target = target;
            s_ambientTarget.Value = target;
        }

        return new Handle(target);
    }

    /// <summary>
    /// 释放观测目标的订阅
    /// </summary>
    /// <param name="target">观测目标</param>
    private static void DisposeTarget(FurionWatchdogObservationTarget target)
    {
        target.UninstalledSubscription.Dispose();
        target.DisabledSubscription.Dispose();
    }

    /// <summary>
    /// 单次绑定的解绑句柄
    /// </summary>
    /// <param name="target">本次绑定的观测目标</param>
    internal sealed class Handle(FurionWatchdogObservationTarget target) : IDisposable
    {
        /// <summary>
        /// 是否已解绑
        /// </summary>
        private int _disposed;

        /// <summary>
        /// 把当前异步流程绑定到本次观测目标
        /// </summary>
        /// <returns>恢复进入前绑定的作用域句柄</returns>
        public IDisposable BeginRequestScope()
        {
            var previous = s_ambientTarget.Value;
            s_ambientTarget.Value = target;
            return new Scope(previous);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            lock (s_targetSync)
            {
                if (s_targets.Remove(target))
                {
                    s_target = s_targets.Count > 0 ? s_targets[^1] : null;
                }

                if (ReferenceEquals(s_ambientTarget.Value, target))
                {
                    s_ambientTarget.Value = null;
                }
            }

            DisposeTarget(target);
        }

        /// <summary>
        /// 恢复进入前的异步绑定
        /// </summary>
        /// <param name="previous">进入作用域前的绑定</param>
        private sealed class Scope(FurionWatchdogObservationTarget? previous) : IDisposable
        {
            /// <summary>
            /// 是否已恢复
            /// </summary>
            private int _disposed;

            /// <inheritdoc />
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    s_ambientTarget.Value = previous;
                }
            }
        }
    }

    /// <summary>
    /// 登记一条超时记录并广播超时事件
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">阶段名</param>
    /// <param name="timeout">本次生效限时</param>
    /// <param name="elapsed">实际耗时</param>
    /// <param name="disposition">超时处置</param>
    /// <param name="resourcesReleased">资源是否已回收</param>
    public static Task TimeoutAsync(string pluginId, string phase, TimeSpan timeout, TimeSpan elapsed,
        FurionWatchdogDisposition disposition, bool resourcesReleased)
    {
        FurionMetrics.WatchdogTimeouts.Add(1, new KeyValuePair<string, object?>("phase", phase));
        var targets = ResolveTargets();
        if (targets.Length == 0)
        {
            return Task.CompletedTask;
        }

        foreach (var target in targets)
        {
            var record = new FurionWatchdogTimeoutRecord(pluginId, phase, timeout, elapsed, disposition,
                resourcesReleased, target.TimeProvider.GetUtcNow());
            target.Store.RecordTimeout(record);
            var eventBus = target.EventBus;
            var payload = new FurionWatchdogTimeoutEvent(record);
            FurionWatchdogObservationChannel.Enqueue(() => eventBus.PublishAsync(payload));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 登记一条监控守卫
    /// </summary>
    /// <remarks>
    /// 观测未装配或已停用、守卫槽已满时不登记，结果为空。
    /// </remarks>
    /// <param name="guard">监控守卫记录</param>
    /// <returns>守卫令牌，未登记时为空</returns>
    /// <exception cref="ArgumentNullException">记录为空或插件标识、范围为空时抛出</exception>
    /// <exception cref="ArgumentException">记录里的插件标识或范围为空或只含空白时抛出</exception>
    public static Task<string?> GuardAsync(FurionWatchdogGuardRecord guard)
    {
        var target = Current;
        return target is null ? s_noGuardTask : Task.FromResult(target.Store.RegisterGuard(guard));
    }

    /// <summary>
    /// 观测未装配时的已完成空结果
    /// </summary>
    /// <returns>守卫令牌，未装配时为空</returns>
    private static readonly Task<string?> s_noGuardTask = Task.FromResult<string?>(null);

    /// <summary>
    /// 注销一条监控守卫
    /// </summary>
    /// <param name="guardToken">登记时返回的守卫令牌，为空时跳过</param>
    public static void CompleteGuard(string? guardToken) => Current?.Store.CompleteGuard(guardToken);

    /// <summary>
    /// 广播放弃观察事件
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">阶段名</param>
    /// <param name="observedOutcome">观察到的结局类别</param>
    public static Task AbandonedAsync(string pluginId, string phase, string observedOutcome)
    {
        var targets = ResolveTargets();
        if (targets.Length == 0)
        {
            return Task.CompletedTask;
        }

        foreach (var target in targets)
        {
            var eventBus = target.EventBus;
            var payload = new FurionWatchdogAbandonedEvent(pluginId, phase, observedOutcome);
            FurionWatchdogObservationChannel.Enqueue(() => eventBus.PublishAsync(payload));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 广播插件隔离事件
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="reasonCode">隔离原因错误码</param>
    /// <param name="phase">隔离阶段名，为空时不带阶段</param>
    public static Task QuarantinedAsync(string pluginId, string reasonCode, string? phase)
    {
        var targets = ResolveTargets();
        if (targets.Length == 0)
        {
            return Task.CompletedTask;
        }

        foreach (var target in targets)
        {
            var eventBus = target.EventBus;
            var payload = new FurionPluginQuarantinedEvent(pluginId, reasonCode, phase);
            FurionWatchdogObservationChannel.Enqueue(() => eventBus.PublishAsync(payload));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 观测写入目标
    /// </summary>
    /// <remarks>
    /// 解绑时释放事件订阅。
    /// </remarks>
    /// <param name="Store">观测存储</param>
    /// <param name="EventBus">事件总线</param>
    /// <param name="TimeProvider">时钟</param>
    /// <param name="UninstalledSubscription">卸载事件订阅句柄</param>
    /// <param name="DisabledSubscription">禁用事件订阅句柄</param>
    internal sealed record FurionWatchdogObservationTarget(
        IFurionWatchdogMonitorStore Store,
        IFurionEventBus EventBus,
        TimeProvider TimeProvider,
        IDisposable UninstalledSubscription,
        IDisposable DisabledSubscription);
}
