// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Watchdog;

/// <summary>
/// 插件看门狗的超时守卫与放弃计数
/// </summary>
internal static partial class FurionPluginWatchdog
{
    /// <summary>
    /// 限时运行进入插件代码的异步回调
    /// </summary>
    /// <remarks>
    /// 超时后取消并放弃未结束任务，宿主继续运行。
    /// </remarks>
    /// <param name="callback">插件回调，入参为本次调用的取消令牌</param>
    /// <param name="call">调用描述</param>
    /// <param name="trackAbandonedInvocations">超时放弃时是否计入按插件在途放弃计数，默认假</param>
    /// <param name="abandonedSettled">被放弃任务真正结束后的回调，空表示不需要</param>
    /// <returns>调用结局，插件异常不向外抛</returns>
    /// <exception cref="ArgumentNullException">回调为空或调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时不是正数时抛出</exception>
    public static async Task<FurionPluginGuardOutcome> GuardAsync(Func<CancellationToken, Task> callback,
        FurionPluginGuardCall call, bool trackAbandonedInvocations = false, Action? abandonedSettled = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ValidateCall(call);

        var started = call.TimeProvider.GetTimestamp();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(call.CancellationToken);
        Task task;
        try
        {
            task = RunDetachedAsync(() => callback(linked.Token), call.FlowExecutionContext);
        }
        catch (Exception ex)
        {
            linked.Dispose();
            return Faulted(ex, call, started);
        }

        if (await WaitWithinTimeoutAsync(task, call.Timeout, call.TimeProvider).ConfigureAwait(false))
        {
            linked.Dispose();
            try
            {
                await task.ConfigureAwait(false);
                return Completed(call, started);
            }
            catch (OperationCanceledException)
            {
                return Canceled(call, started);
            }
            catch (Exception ex)
            {
                return Faulted(ex, call, started);
            }
        }

        await CancelSafelyAsync(linked, call.PluginId, call.Phase, call.Logger).ConfigureAwait(false);
        Abandon(task, linked, call.TimeProvider, call.PluginId, call.Phase, call.Logger,
            trackAbandonedInvocations, abandonedSettled);
        return await TimedOutAsync(call, started);
    }

    /// <summary>
    /// 限时运行插件异步回调并取回结果
    /// </summary>
    /// <remarks>
    /// 结果只在结局为完成时有效，异常与超时都归一为结局返回。
    /// </remarks>
    /// <typeparam name="T">结果类型</typeparam>
    /// <param name="callback">插件回调，入参为本次调用的取消令牌</param>
    /// <param name="call">调用描述</param>
    /// <returns>调用结局与结果，结果仅在完成时有效</returns>
    /// <exception cref="ArgumentNullException">回调为空或调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时不是正数时抛出</exception>
    public static async Task<(FurionPluginGuardOutcome Outcome, T? Result)> GuardResultAsync<T>(
        Func<CancellationToken, Task<T>> callback, FurionPluginGuardCall call)
    {
        ArgumentNullException.ThrowIfNull(callback);
        T? result = default;
        var outcome = await GuardAsync(
            async token => result = await callback(token).ConfigureAwait(false),
            call).ConfigureAwait(false);
        return (outcome, result);
    }

    /// <summary>
    /// 限时释放一个可能来自插件的可释放对象
    /// </summary>
    /// <remarks>
    /// 超时后不等待释放结束，释放可能继续在后台运行。
    /// 资源为空时直接返回完成结局。
    /// </remarks>
    /// <param name="resource">待释放对象，为空或不可释放时按正常完成返回</param>
    /// <param name="call">调用描述</param>
    /// <returns>释放结局，超时或异常不向外抛</returns>
    /// <exception cref="ArgumentNullException">资源不为空且调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">资源不为空且插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">资源不为空且限时不是正数时抛出</exception>
    public static async ValueTask<FurionPluginGuardOutcome> DisposeResourceAsync(object? resource,
        FurionPluginGuardCall call)
    {
        if (resource is null)
        {
            return new FurionPluginGuardOutcome(FurionPluginGuardStatus.Completed, null, TimeSpan.Zero);
        }

        ValidateCall(call);
        return resource switch
        {
            IAsyncDisposable asyncDisposable => await GuardAsync(_ => asyncDisposable.DisposeAsync().AsTask(), call)
                .ConfigureAwait(false),
            IDisposable disposable => await RunBlockingAsync(disposable.Dispose, call),
            _ => new FurionPluginGuardOutcome(FurionPluginGuardStatus.Completed, null, TimeSpan.Zero)
        };
    }

    /// <summary>
    /// 限时释放可释放对象并阻塞到出结果
    /// </summary>
    /// <remarks>
    /// 仅供无法异步化的同步释放路径使用，调用线程最多阻塞一个限时。
    /// 不得在锁内或热路径调用。
    /// </remarks>
    /// <param name="resource">待释放对象，为空或不可释放时按正常完成返回</param>
    /// <param name="call">调用描述</param>
    /// <returns>释放结局，超时或异常不向外抛</returns>
    /// <exception cref="ArgumentNullException">资源不为空且调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">资源不为空且插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">资源不为空且限时不是正数时抛出</exception>
    public static FurionPluginGuardOutcome DisposeResource(object? resource, in FurionPluginGuardCall call)
    {
        return resource is null
            ? new FurionPluginGuardOutcome(FurionPluginGuardStatus.Completed, null, TimeSpan.Zero)
            : DisposeResourceAsync(resource, call).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    /// 限时执行同步回调并阻塞到出结果
    /// </summary>
    /// <remarks>
    /// 仅供无法异步化的同步释放路径使用，调用线程最多阻塞一个限时。
    /// 同步回调不接受取消令牌，超时只能放弃等待并观察被放弃任务。
    /// 不得在热路径或锁内调用。
    /// </remarks>
    /// <param name="action">进入插件或外部代码的同步回调</param>
    /// <param name="call">调用描述</param>
    /// <returns>调用结局，超时或异常不向外抛</returns>
    /// <exception cref="ArgumentNullException">回调为空或调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时不是正数时抛出</exception>
    public static FurionPluginGuardOutcome GuardBlocking(Action action, in FurionPluginGuardCall call)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RunBlockingAsync(action, call).GetAwaiter().GetResult();
    }

    /// <summary>
    /// 限时执行同步回调并异步等待结局
    /// </summary>
    /// <remarks>
    /// 调用方异步等待，不阻塞持锁线程。
    /// 同步回调不接受取消令牌，超时只能放弃等待并观察被放弃任务。
    /// </remarks>
    /// <param name="action">进入插件或外部代码的同步回调</param>
    /// <param name="call">调用描述</param>
    /// <returns>调用结局，超时或异常不向外抛</returns>
    /// <exception cref="ArgumentNullException">回调为空或调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时不是正数时抛出</exception>
    public static Task<FurionPluginGuardOutcome> GuardBlockingAsync(Action action, FurionPluginGuardCall call)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RunBlockingAsync(action, call);
    }

    /// <summary>
    /// 在插件边界执行同步激活并包装异常
    /// </summary>
    /// <remarks>
    /// 插件抛出的非契约异常包装为带插件标识的操作异常，取消与契约异常原样抛回。
    /// </remarks>
    /// <typeparam name="T">激活出的服务或能力实例类型</typeparam>
    /// <param name="activate">同步激活回调，返回服务或能力实例</param>
    /// <param name="pluginId">被激活代码归属的插件标识</param>
    /// <param name="phase">激活阶段，取看门狗阶段常量</param>
    /// <param name="subject">被激活的服务或能力契约名</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>激活出的实例</returns>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识、阶段或契约名为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件构造或工厂抛出非契约异常时包装抛出</exception>
    /// <exception cref="OperationCanceledException">插件抛出取消异常时原样抛出</exception>
    public static T GuardActivation<T>(Func<T> activate, string pluginId, string phase, string subject, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(activate);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(phase);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            return activate();
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not FurionException)
        {
            logger.LogError(ex, "Plugin {PluginId} {Phase} failed activating {Subject}.", pluginId, phase, subject);
            throw FurionPluginOperationException.ActivationFailed(pluginId, phase, subject, ex);
        }
    }

    /// <summary>
    /// 限时执行一次插件服务构造
    /// </summary>
    /// <remarks>
    /// 超时只放弃等待，被放弃的构造可能继续运行到结束。
    /// </remarks>
    /// <typeparam name="T">构造出的服务实例类型</typeparam>
    /// <param name="activate">同步构造回调，返回服务实例</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">激活阶段</param>
    /// <param name="subject">被激活的服务契约名</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeout">构造限时</param>
    /// <param name="timeProvider">时间提供器</param>
    /// <returns>构造出的实例</returns>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识、阶段或契约为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时不为正时抛出</exception>
    /// <exception cref="FurionPluginOperationException">构造抛出非契约异常或超时时抛出</exception>
    public static T GuardActivationWithTimeout<T>(Func<T> activate, string pluginId, string phase, string subject,
        ILogger logger, TimeSpan timeout, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(activate);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(phase);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        T? result = default;
        var call = new FurionPluginGuardCall(pluginId, phase, timeout, logger, timeProvider,
            FlowExecutionContext: true);
        var outcome = GuardBlocking(() => result = activate(), call);
        switch (outcome.Status)
        {
            case FurionPluginGuardStatus.TimedOut:
                throw FurionPluginOperationException.WatchdogTimeout(pluginId, phase, timeout);
            case FurionPluginGuardStatus.Faulted when outcome.Exception is OperationCanceledException canceled:
                throw canceled;
            case FurionPluginGuardStatus.Faulted when outcome.Exception is FurionException furionException:
                throw furionException;
            case FurionPluginGuardStatus.Faulted:
                logger.LogError(outcome.Exception, "Plugin {PluginId} {Phase} failed activating {Subject}.", pluginId,
                    phase, subject);
                throw FurionPluginOperationException.ActivationFailed(pluginId, phase, subject,
                    outcome.Exception ?? new InvalidOperationException("The plugin activation failed."));
            default:
                return result!;
        }
    }

    /// <summary>
    /// 限时执行同步回调
    /// </summary>
    /// <remarks>
    /// 同步回调不接受取消令牌，超时只能放弃等待。
    /// </remarks>
    /// <param name="action">同步回调</param>
    /// <param name="call">调用描述</param>
    /// <returns>调用结局</returns>
    private static async Task<FurionPluginGuardOutcome> RunBlockingAsync(Action action, FurionPluginGuardCall call)
    {
        ValidateCall(call);
        var started = call.TimeProvider.GetTimestamp();
        Task task;
        try
        {
            task = RunDetachedAsync(action, call.FlowExecutionContext);
        }
        catch (Exception ex)
        {
            return Faulted(ex, call, started);
        }

        if (await WaitWithinTimeoutAsync(task, call.Timeout, call.TimeProvider).ConfigureAwait(false))
        {
            try
            {
                await task.ConfigureAwait(false);
                return Completed(call, started);
            }
            catch (OperationCanceledException)
            {
                return Canceled(call, started);
            }
            catch (Exception ex)
            {
                return Faulted(ex, call, started);
            }
        }

        FurionAbandonedCallbackRegistry.Record(call.PluginId, call.Phase);
        _ = ObserveAbandonedAsync(task, null, call.PluginId, call.Phase, call.Logger);
        return await TimedOutAsync(call, started);
    }

    /// <summary>
    /// 构造正常完成结局
    /// </summary>
    /// <param name="call">调用描述</param>
    /// <param name="started">计时起点</param>
    /// <returns>正常完成结局</returns>
    private static FurionPluginGuardOutcome Completed(in FurionPluginGuardCall call, long started) =>
        new(FurionPluginGuardStatus.Completed, null, call.TimeProvider.GetElapsedTime(started));

    /// <summary>
    /// 构造取消结局
    /// </summary>
    /// <param name="call">调用描述</param>
    /// <param name="started">计时起点</param>
    /// <returns>取消结局</returns>
    private static FurionPluginGuardOutcome Canceled(in FurionPluginGuardCall call, long started) =>
        new(FurionPluginGuardStatus.Canceled, null, call.TimeProvider.GetElapsedTime(started));

    /// <summary>
    /// 记录异常并构造故障结局
    /// </summary>
    /// <param name="exception">触发故障的异常</param>
    /// <param name="call">调用描述</param>
    /// <param name="started">计时起点</param>
    /// <returns>故障结局，带触发故障的异常与耗时</returns>
    private static FurionPluginGuardOutcome Faulted(Exception exception, in FurionPluginGuardCall call, long started)
    {
        call.Logger.LogError(exception, "Plugin {PluginId} {Phase} threw an unhandled exception.", call.PluginId,
            call.Phase);
        return new FurionPluginGuardOutcome(FurionPluginGuardStatus.Faulted, exception,
            call.TimeProvider.GetElapsedTime(started));
    }

    /// <summary>
    /// 登记超时观测、记录日志并构造超时结局
    /// </summary>
    /// <param name="call">调用描述</param>
    /// <param name="started">计时起点</param>
    /// <returns>超时结局，异常为看门狗超时异常</returns>
    private static async Task<FurionPluginGuardOutcome> TimedOutAsync(FurionPluginGuardCall call, long started)
    {
        var elapsed = call.TimeProvider.GetElapsedTime(started);
        await FurionWatchdogObservation.TimeoutAsync(call.PluginId, call.Phase, call.Timeout, elapsed,
            FurionWatchdogDisposition.Canceled, resourcesReleased: false);
        call.Logger.LogWarning("Plugin {PluginId} {Phase} exceeded the timeout of {Timeout} and was abandoned.",
            call.PluginId, call.Phase, call.Timeout);
        return new FurionPluginGuardOutcome(FurionPluginGuardStatus.TimedOut,
            FurionPluginOperationException.WatchdogTimeout(call.PluginId, call.Phase, call.Timeout), elapsed);
    }

    /// <summary>
    /// 把异步回调投到线程池执行
    /// </summary>
    /// <remarks>
    /// 请求路径保留执行上下文，后台路径抑制流动。
    /// </remarks>
    /// <param name="work">要执行的异步回调</param>
    /// <param name="flowExecutionContext">是否保留执行上下文</param>
    private static Task RunDetachedAsync(Func<Task> work, bool flowExecutionContext)
    {
        if (flowExecutionContext)
        {
            return Task.Run(() => FurionPluginCallbackContext.RunAsync(work));
        }

        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(() => FurionPluginCallbackContext.RunAsync(work));
        }
    }

    /// <summary>
    /// 把同步回调投到线程池执行
    /// </summary>
    /// <remarks>
    /// 请求路径保留执行上下文，后台路径抑制流动。
    /// </remarks>
    /// <param name="work">要执行的同步回调</param>
    /// <param name="flowExecutionContext">是否保留执行上下文</param>
    private static Task RunDetachedAsync(Action work, bool flowExecutionContext)
    {
        if (flowExecutionContext)
        {
            return Task.Run(() => FurionPluginCallbackContext.Run(work));
        }

        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(() => FurionPluginCallbackContext.Run(work));
        }
    }

    /// <summary>
    /// 校验调用描述
    /// </summary>
    /// <param name="call">调用描述</param>
    /// <exception cref="ArgumentNullException">调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时不是正数时抛出</exception>
    private static void ValidateCall(in FurionPluginGuardCall call)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(call.PluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(call.Phase);
        ArgumentNullException.ThrowIfNull(call.Logger);
        ArgumentNullException.ThrowIfNull(call.TimeProvider);
        if (call.Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(call), "The guard timeout must be positive.");
        }
    }

    /// <summary>
    /// 记录一次在途放弃调用，达到上限时隔离
    /// </summary>
    /// <remarks>
    /// 放弃发生时调用，被放弃任务结束后由观察方递减。
    /// 隔离只判定一次，重复达到上限不重复记日志与广播。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">被放弃调用所在的阶段</param>
    /// <param name="logger">日志记录器</param>
    private static void RecordAbandonedInFlight(string pluginId, string phase, ILogger logger)
    {
        var abandonedInFlight = FurionAbandonedInvocationCensus.Increment(pluginId);
        if (abandonedInFlight < FurionAbandonedInvocationCensus.Cap
            || !FurionInvocationTimeoutQuarantine.Quarantine(pluginId))
        {
            return;
        }

        logger.LogError(
            "Plugin {PluginId} has {AbandonedCount} abandoned {Phase} calls still in flight (cap {Cap}); the plugin is quarantined: endpoint requests fail fast, event deliveries to its handlers are skipped and no new health checks are started until the host restarts.",
            pluginId, abandonedInFlight, phase, FurionAbandonedInvocationCensus.Cap);
        _ = FurionWatchdogObservation.QuarantinedAsync(pluginId, FurionDefaults.WatchdogTimeoutCode, phase);
    }

    /// <summary>
    /// 记录一次被放弃调用真正结束
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    internal static void ReleaseAbandonedInFlight(string pluginId) =>
        FurionAbandonedInvocationCensus.Decrement(pluginId);
}
