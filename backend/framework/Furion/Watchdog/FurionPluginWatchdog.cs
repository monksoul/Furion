// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;

namespace Furion.Watchdog;

/// <summary>
/// 插件看门狗
/// </summary>
/// <remarks>
/// 生命周期回调、事件处理器与端点处理都在限时内运行，超时取消并放弃。
/// 未开始响应时回写 504，已开始响应按写出间隔判定，连续无写出才断开。
/// CPU 死循环无法取消线程，超时后放弃任务，挂死线程不回收。
/// </remarks>
internal static partial class FurionPluginWatchdog
{
    /// <summary>
    /// 端点调用守卫归因范围
    /// </summary>
    private const string InvocationGuardScope = "endpoint";

    /// <summary>
    /// 限时运行插件生命周期回调
    /// </summary>
    /// <remarks>
    /// 超时后取消并放弃未结束任务，宿主继续运行。
    /// 插件回调里重入变更操作按稳定错误码快速失败。
    /// </remarks>
    /// <param name="callback">生命周期回调</param>
    /// <param name="timeout">限时上限</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="phase">生命周期阶段，取看门狗阶段常量</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时间提供器，控制超时与耗时测量</param>
    /// <param name="cancellationToken">宿主取消令牌</param>
    /// <exception cref="ArgumentNullException">回调或必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时上限非正数时抛出</exception>
    /// <exception cref="OperationCanceledException">宿主取消令牌触发且回调以取消结束时抛出</exception>
    /// <exception cref="Exception">回调在限时内抛出的异常原样抛出</exception>
    /// <exception cref="FurionPluginOperationException">回调超过限时上限时抛出</exception>
    public static async Task RunLifecycleAsync(Func<CancellationToken, Task> callback, TimeSpan timeout,
        string pluginId, string phase, ILogger logger, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(phase);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        var started = timeProvider.GetTimestamp();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task callbackTask;
        try
        {
            using (ExecutionContext.SuppressFlow())
            {
                callbackTask = Task.Run(() => FurionPluginCallbackContext.RunAsync(() => callback(linked.Token)),
                    CancellationToken.None);
            }
        }
        catch (Exception)
        {
            linked.Dispose();
            throw;
        }

        if (await WaitWithinTimeoutAsync(callbackTask, timeout, timeProvider))
        {
            linked.Dispose();
            await callbackTask;
            return;
        }

        await CancelSafelyAsync(linked, pluginId, phase, logger).ConfigureAwait(false);
        Abandon(callbackTask, linked, timeProvider, pluginId, phase, logger);
        await FurionWatchdogObservation.TimeoutAsync(pluginId, phase, timeout, timeProvider.GetElapsedTime(started),
            FurionWatchdogDisposition.Canceled, resourcesReleased: false);
        throw FurionPluginOperationException.WatchdogTimeout(pluginId, phase, timeout);
    }

    /// <summary>
    /// 限时运行事件处理器
    /// </summary>
    /// <remarks>
    /// 处理器阻塞或死循环不会卡住投递线程，异常、取消与超时归一为结局返回。
    /// 超时只取消本次处理器，不连坐插件的归属取消源。
    /// 插件归属的处理器超时计入在途放弃计数，达到上限后插件被隔离，大脑不计入。
    /// </remarks>
    /// <param name="handler">事件处理器</param>
    /// <param name="timeout">限时上限</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="payload">事件负载，异常日志里按类型名标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟，控制超时与耗时测量</param>
    /// <param name="ambientTenant">发布方租户，默认空，为空表示主机域</param>
    /// <param name="tenantScope">租户切换点，默认空，为空时保持原租户</param>
    /// <param name="ownership">归属取消令牌，插件卸载或禁用时取消</param>
    /// <param name="caller">发布方取消令牌</param>
    /// <returns>守卫执行结局</returns>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时上限非正数时抛出</exception>
    public static async Task<FurionEventHandlerOutcome> RunEventHandlerAsync(Func<CancellationToken, Task> handler,
        TimeSpan timeout, string pluginId, object payload, ILogger logger, TimeProvider timeProvider,
        FurionTenantIdentity? ambientTenant = null, IFurionTenantScope? tenantScope = null,
        CancellationToken ownership = default, CancellationToken caller = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        var started = timeProvider.GetTimestamp();

        var linked = CreateLinkedTokenSource(ownership, caller, out var token);
        Task handlerTask;
        try
        {
            using (ExecutionContext.SuppressFlow())
            {
                var invocation = new EventHandlerInvocation(handler, ambientTenant, tenantScope, token);
                handlerTask = Task.Run(invocation.InvokeAsync, CancellationToken.None);
            }
        }
        catch (Exception)
        {
            linked.Dispose();
            throw;
        }

        if (handlerTask.IsCompleted || await WaitWithinTimeoutAsync(handlerTask, timeout, timeProvider))
        {
            return ClassifyEventHandler(handlerTask, linked, pluginId, payload, logger, token);
        }

        await CancelSafelyAsync(linked, pluginId, FurionDefaults.WatchdogEventPhase, logger).ConfigureAwait(false);
        Abandon(handlerTask, linked, timeProvider, pluginId, FurionDefaults.WatchdogEventPhase, logger,
            trackAbandonedInvocations: !string.Equals(pluginId, FurionDefaults.BrainId, StringComparison.Ordinal));
        await FurionWatchdogObservation.TimeoutAsync(pluginId, FurionDefaults.WatchdogEventPhase, timeout,
            timeProvider.GetElapsedTime(started), FurionWatchdogDisposition.Canceled, resourcesReleased: false);
        return FurionEventHandlerOutcome.TimedOut;
    }

    /// <summary>
    /// 在发布方租户内执行事件处理器
    /// </summary>
    /// <remarks>
    /// 发布方有租户时切到该租户执行，结束还原，无租户不切换。
    /// </remarks>
    /// <param name="handler">事件处理器</param>
    /// <param name="ambientTenant">发布方租户，为空表示主机域</param>
    /// <param name="tenantScope">租户切换点，为空时保持原租户</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task InvokeHandlerWithTenantAsync(Func<CancellationToken, Task> handler,
        FurionTenantIdentity? ambientTenant, IFurionTenantScope? tenantScope, CancellationToken cancellationToken)
    {
        using var tenantLease = ambientTenant is not null && tenantScope is not null
            ? tenantScope.Change(ambientTenant)
            : null;
        await handler(cancellationToken);
    }

    /// <summary>
    /// 归一已完成事件处理器任务的结局
    /// </summary>
    /// <param name="task">已完成的处理器任务</param>
    /// <param name="linked">本次投递专属取消源，收尾时释放</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="payload">事件负载，异常日志里按类型名标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="token">本次投递的取消令牌</param>
    /// <returns>守卫执行结局</returns>
    private static FurionEventHandlerOutcome ClassifyEventHandler(Task task, CancellationTokenSource linked,
        string pluginId, object payload, ILogger logger, CancellationToken token)
    {
        try
        {
            switch (task.Status)
            {
                case TaskStatus.RanToCompletion:
                    return FurionEventHandlerOutcome.Delivered;
                case TaskStatus.Canceled when token.IsCancellationRequested:
                    return FurionEventHandlerOutcome.Canceled;
                case TaskStatus.Canceled:
                    logger.LogError(
                        "Event handler for {EventType} from {PluginId} canceled itself without the watchdog or ownership token; it is treated as faulted.",
                        payload.GetType().Name, pluginId);
                    return FurionEventHandlerOutcome.Faulted;
            }

            if (task.Exception?.GetBaseException() is { } error)
            {
                var errorCode = error is FurionException failure ? FurionErrorCodes.Resolve(pluginId, failure) : null;
                logger.LogError(error,
                    "Event handler for {EventType} from {PluginId} failed and was skipped. ErrorCode={ErrorCode}.",
                    payload.GetType().Name, pluginId, errorCode);
            }

            return FurionEventHandlerOutcome.Faulted;
        }
        finally
        {
            linked.Dispose();
        }
    }

    /// <summary>
    /// 限时执行插件 HTTP 处理
    /// </summary>
    /// <remarks>
    /// 未开始响应先写 504，响应按写出间隔、请求体按读取间隔判定，连续无活动才断开。
    /// 处理器在首个 await 前卡住超限会被隔离，后续请求返回 504。
    /// 放弃的处理只记录观测并计数，超时后恢复请求中止令牌与请求体。
    /// </remarks>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="invoke">被守卫的处理</param>
    /// <param name="timeout">处理限时</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟，控制超时与耗时测量</param>
    /// <param name="maximumTimeout">含上传在内的总等待上限，默认空表示取限时的十倍</param>
    /// <returns>限时内完成返回真，超时或隔离返回假</returns>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时非正数或总等待上限非正数时抛出</exception>
    public static async Task<bool> GuardHttpRequestAsync(HttpContext httpContext, Func<Task> invoke, TimeSpan timeout,
        string pluginId, ILogger logger, TimeProvider timeProvider, TimeSpan? maximumTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(invoke);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        var totalWait = maximumTimeout ?? FurionPluginInvocationTimeouts.Scale(timeout, FurionPluginInvocationTimeouts.Multiplier);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(totalWait, TimeSpan.Zero);

        if (!FurionInvocationTimeoutQuarantine.IsQuarantined(pluginId)
            && FurionInvocationStallMonitor.TryGetStall(pluginId, timeout, timeProvider, out var stalledFor))
        {
            logger.LogWarning(
                "Plugin {PluginId} has stayed inside the synchronous section of its HTTP handler for {StalledFor} without reaching the first await; that section cannot be cancelled or timed out by the host. The plugin is quarantined and further requests are rejected with 504.",
                pluginId,
                stalledFor);
            _ = FurionInvocationTimeoutQuarantine.Quarantine(pluginId);
        }

        if (FurionInvocationTimeoutQuarantine.IsQuarantined(pluginId))
        {
            await WriteQuarantinedAsync(httpContext, pluginId).ConfigureAwait(false);
            return false;
        }

        var started = timeProvider.GetTimestamp();
        var now = timeProvider.GetUtcNow();
        var guardToken = await FurionWatchdogObservation.GuardAsync(new FurionWatchdogGuardRecord(pluginId,
            FurionDefaults.WatchdogInvocationPhase, InvocationGuardScope, now, now + totalWait));
        var originalAborted = httpContext.RequestAborted;
        var timeoutSource = originalAborted.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(originalAborted)
            : new CancellationTokenSource();
        var linkedToken = timeoutSource.Token;
        httpContext.RequestAborted = linkedToken;
        var originalBody = httpContext.Response.Body;
        var activity = new FurionResponseActivityStream(originalBody, timeProvider);
        httpContext.Response.Body = activity;
        var originalRequestBody = httpContext.Request.Body;
        FurionRequestActivityStream? requestActivity = null;
        if (originalRequestBody is not null)
        {
            requestActivity = new FurionRequestActivityStream(originalRequestBody, timeProvider);
            httpContext.Request.Body = requestActivity;
        }

        var handedOff = false;
        try
        {
            var handledStarted = new int[1];
            var handlerState = new HttpHandlerStart(invoke, pluginId, timeProvider, handledStarted);
            var handlerTask = Task.Run(handlerState.Start, CancellationToken.None);

            if (handlerTask.IsCompleted
                || await WaitWhileUploadingAsync(handlerTask, timeout, totalWait, timeProvider, requestActivity, started)
                    .ConfigureAwait(false))
            {
                await handlerTask;
                FurionInvocationTimeoutQuarantine.Reset(pluginId);
                httpContext.RequestAborted = originalAborted;
                return true;
            }

            var responseStarted = httpContext.Response.HasStarted;
            if (responseStarted)
            {
                while (!handlerTask.IsCompleted)
                {
                    var idle = timeProvider.GetElapsedTime(activity.LastActivityTimestamp);
                    if (idle >= timeout)
                    {
                        break;
                    }

                    if (await WaitWithinTimeoutAsync(handlerTask, timeout - idle, timeProvider))
                    {
                        break;
                    }
                }

                if (handlerTask.IsCompleted)
                {
                    await handlerTask;
                    FurionInvocationTimeoutQuarantine.Reset(pluginId);
                    httpContext.RequestAborted = originalAborted;
                    return true;
                }
            }

            var elapsed = timeProvider.GetElapsedTime(started);
            responseStarted = httpContext.Response.HasStarted;
            var wroteGatewayTimeout = false;
            if (!responseStarted)
            {
                try
                {
                    await FurionProblemResponse.WriteAsync(httpContext, StatusCodes.Status504GatewayTimeout,
                        FurionDefaults.WatchdogTimeoutCode, "Gateway Timeout", "Plugin handler timed out.", pluginId,
                        cancellationToken: CancellationToken.None);
                    await httpContext.Response.CompleteAsync().ConfigureAwait(false);
                    wroteGatewayTimeout = true;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogDebug(exception,
                        "Writing the 504 response for timed-out plugin {PluginId} failed; the connection is aborted instead.",
                        pluginId);
                }
            }

            await CancelSafelyAsync(timeoutSource, pluginId, FurionDefaults.WatchdogInvocationPhase, logger).ConfigureAwait(false);
            var handlerStartDeadline = timeProvider.GetTimestamp();
            var handlerStartRealDeadline = Stopwatch.GetTimestamp();
            while (Volatile.Read(ref handledStarted[0]) == 0
                   && timeProvider.GetElapsedTime(handlerStartDeadline) < s_handlerStartGrace
                   && Stopwatch.GetElapsedTime(handlerStartRealDeadline) < s_handlerStartGrace)
            {
                await Task.Delay(s_handlerStartPollInterval, CancellationToken.None).ConfigureAwait(false);
            }

            RestoreResponseBody(httpContext, activity, originalBody);
            RestoreRequestBody(httpContext, requestActivity, originalRequestBody);
            var handledOutside = httpContext.Items.ContainsKey(FurionTimeoutCoordination.NativeTimeoutResponseItemKey);
            if (!wroteGatewayTimeout && !handledOutside)
            {
                httpContext.Abort();
            }

            handedOff = true;
            AbandonInvocation(handlerTask, timeoutSource, timeProvider, pluginId, logger);
            if (httpContext.RequestAborted == linkedToken)
            {
                httpContext.RequestAborted = originalAborted;
            }

            await FurionWatchdogObservation.TimeoutAsync(pluginId, FurionDefaults.WatchdogInvocationPhase, timeout,
                elapsed, FurionWatchdogDisposition.GatewayTimeout, resourcesReleased: false);
            if (FurionInvocationTimeoutQuarantine.RecordTimeout(pluginId))
            {
                await FurionWatchdogObservation.QuarantinedAsync(pluginId, FurionDefaults.WatchdogTimeoutCode,
                    FurionDefaults.WatchdogInvocationPhase);
                logger.LogError(
                    "Plugin {PluginId} endpoint invocation was quarantined after {Threshold} consecutive timeouts; further requests fail fast until the host restarts.",
                    pluginId, FurionInvocationTimeoutQuarantine.Threshold);
            }

            return false;
        }
        finally
        {
            if (!handedOff)
            {
                RestoreResponseBody(httpContext, activity, originalBody);
                RestoreRequestBody(httpContext, requestActivity, originalRequestBody);
                if (httpContext.RequestAborted == linkedToken)
                {
                    httpContext.RequestAborted = originalAborted;
                }

                timeoutSource.Dispose();
            }

            FurionWatchdogObservation.CompleteGuard(guardToken);
        }
    }

    /// <summary>
    /// 限时等待处理结束，客户端仍在上传请求体时继续等待
    /// </summary>
    /// <remarks>
    /// 连续一个限时没有读取请求体即判定超时。
    /// 总等待达到上限即判定超时。
    /// </remarks>
    /// <param name="task">被限时的任务</param>
    /// <param name="timeout">单次限时</param>
    /// <param name="totalWait">总等待上限</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="requestActivity">请求体活动记录流，为空时按单次限时判定</param>
    /// <param name="started">计时起点</param>
    /// <returns>限时内完成返回真</returns>
    private static async Task<bool> WaitWhileUploadingAsync(Task task, TimeSpan timeout, TimeSpan totalWait,
        TimeProvider timeProvider, FurionRequestActivityStream? requestActivity, long started)
    {
        while (await WaitWithinTimeoutAsync(task, timeout, timeProvider).ConfigureAwait(false) == false)
        {
            if (requestActivity is null
                || timeProvider.GetElapsedTime(requestActivity.LastActivityTimestamp) >= timeout
                || timeProvider.GetElapsedTime(started) >= totalWait)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 还原被活动记录流包裹的请求体
    /// </summary>
    /// <remarks>
    /// 当前请求体仍是本次包装流时还原原流。
    /// 已被后续中间件替换时保持替换后的流。
    /// </remarks>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="activity">活动记录流，为空时不做处理</param>
    /// <param name="originalBody">原始请求体</param>
    private static void RestoreRequestBody(HttpContext httpContext, Stream? activity, Stream? originalBody)
    {
        if (activity is not null && ReferenceEquals(httpContext.Request.Body, activity))
        {
            httpContext.Request.Body = originalBody!;
        }
    }

    /// <summary>
    /// 还原被活动记录流包裹的响应体
    /// </summary>
    /// <remarks>
    /// 当前响应体仍是本次包装流时还原原流。
    /// 已被后续中间件替换时保持替换后的流。
    /// </remarks>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="activity">活动记录流</param>
    /// <param name="originalBody">原始响应体</param>
    private static void RestoreResponseBody(HttpContext httpContext, Stream activity, Stream originalBody)
    {
        if (ReferenceEquals(httpContext.Response.Body, activity))
        {
            httpContext.Response.Body = originalBody;
        }
    }

    /// <summary>
    /// 回写已隔离插件的快速失败响应
    /// </summary>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="pluginId">插件标识</param>
    private static async Task WriteQuarantinedAsync(HttpContext httpContext, string pluginId)
    {
        try
        {
            await FurionProblemResponse.WriteAsync(
                httpContext,
                StatusCodes.Status504GatewayTimeout,
                FurionDefaults.WatchdogTimeoutCode,
                "Gateway Timeout",
                "Plugin endpoint invocation is quarantined after repeated timeouts.",
                pluginId,
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            httpContext.Abort();
        }
    }

    /// <summary>
    /// 按取消令牌可取消性创建链接取消源
    /// </summary>
    /// <remarks>
    /// 本次投递始终持有独立取消源，超时取消只作用于这份源。
    /// 两个输入都不可取消时创建普通取消源。
    /// </remarks>
    /// <param name="first">第一个取消令牌</param>
    /// <param name="second">第二个取消令牌</param>
    /// <param name="token">实际用于处理器的取消令牌</param>
    /// <returns>本次投递专属取消源</returns>
    private static CancellationTokenSource CreateLinkedTokenSource(CancellationToken first, CancellationToken second, out CancellationToken token)
    {
        var linked = first.CanBeCanceled && second.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(first, second)
            : first.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(first)
                : second.CanBeCanceled
                    ? CancellationTokenSource.CreateLinkedTokenSource(second)
                    : new CancellationTokenSource();
        token = linked.Token;
        return linked;
    }

    /// <summary>
    /// 限时等待任务完成
    /// </summary>
    /// <remarks>
    /// 限时内结束即返回真，失败或取消也算结束，结局由调用方读取。
    /// 任务以 TimeoutException 结束时按已完成处理。
    /// </remarks>
    /// <param name="task">被限时的任务</param>
    /// <param name="timeout">限时上限</param>
    /// <param name="timeProvider">时钟，驱动超时计时</param>
    /// <returns>限时内完成返回真</returns>
    /// <exception cref="ArgumentNullException">任务或时钟为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时上限为负或超出范围时抛出</exception>
    internal static async Task<bool> WaitWithinTimeoutAsync(Task task, TimeSpan timeout, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(timeProvider);
        try
        {
            await task.WaitAsync(timeout, timeProvider).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return task.IsCompleted;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// 取消源收尾宽限，30 秒
    /// </summary>
    /// <remarks>
    /// 取消源在宽限期到期或任务结束后释放。
    /// </remarks>
    private static readonly TimeSpan s_abandonedCancellationGrace = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 取消回调的等待上限，250 毫秒
    /// </summary>
    /// <remarks>
    /// 取消回调未在上限内返回只记警告，超时观测与放弃流程照常推进。
    /// </remarks>
    private static readonly TimeSpan s_cancelCallbackWait = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// 超时后等待处理器启动的宽限，1 秒
    /// </summary>
    private static readonly TimeSpan s_handlerStartGrace = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 等待处理器启动的轮询间隔，5 毫秒
    /// </summary>
    private static readonly TimeSpan s_handlerStartPollInterval = TimeSpan.FromMilliseconds(5);

    /// <summary>
    /// 放弃超时的回调任务
    /// </summary>
    /// <remarks>
    /// 取消源只释放一次。
    /// 宽限期内迟启动的回调仍能注册到取消。
    /// </remarks>
    /// <param name="callbackTask">被放弃的任务</param>
    /// <param name="linked">取消信号源</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="phase">调用阶段</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="trackAbandonedInvocations">是否把本次放弃计入按插件在途放弃计数，默认假</param>
    /// <param name="abandonedSettled">被放弃任务真正结束后的回调，为空表示不需要</param>
    private static void Abandon(Task callbackTask, CancellationTokenSource linked, TimeProvider timeProvider,
        string pluginId, string phase, ILogger logger, bool trackAbandonedInvocations = false,
        Action? abandonedSettled = null)
    {
        FurionAbandonedCallbackRegistry.Record(pluginId, phase);
        if (trackAbandonedInvocations)
        {
            RecordAbandonedInFlight(pluginId, phase, logger);
        }

        var release = new CancellationRelease(linked, pluginId, phase, logger);
        ScheduleCancellationRelease(release, timeProvider);
        _ = ObserveAbandonedAsync(callbackTask, release, pluginId, phase, logger, trackAbandonedInvocations,
            abandonedSettled);
    }

    /// <summary>
    /// 安排取消源在宽限期后释放
    /// </summary>
    /// <param name="release">取消源释放方</param>
    /// <param name="timeProvider">时钟</param>
    private static void ScheduleCancellationRelease(CancellationRelease release, TimeProvider timeProvider)
    {
        _ = Task.Delay(s_abandonedCancellationGrace, timeProvider).ContinueWith(
            _ => release.Release(afterGrace: true),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>
    /// 取消源的单一释放方
    /// </summary>
    /// <remarks>
    /// 重复调用只有第一次生效。
    /// </remarks>
    /// <param name="source">取消源</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="phase">调用阶段</param>
    /// <param name="logger">日志记录器</param>
    internal sealed class CancellationRelease(
        CancellationTokenSource source,
        string pluginId,
        string phase,
        ILogger logger)
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        private int _released;

        /// <summary>
        /// 释放取消源
        /// </summary>
        /// <param name="afterGrace">是否由宽限期到期触发</param>
        public void Release(bool afterGrace)
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            source.Dispose();
            if (afterGrace)
            {
                logger.LogDebug(
                    "Abandoned plugin {PluginId} {Phase} cancellation source was released after the grace window without the callback finishing.",
                    pluginId,
                    phase);
            }
        }
    }

    /// <summary>
    /// 观察被放弃任务的结局
    /// </summary>
    /// <remarks>
    /// 任务结局只记日志并广播放弃观察事件，不抛出。
    /// </remarks>
    /// <param name="task">被放弃的任务</param>
    /// <param name="release">取消源释放方，为空时只观察结局</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="phase">调用阶段</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="trackAbandonedInvocations">本次放弃是否已计入按插件在途放弃计数，默认假</param>
    /// <param name="abandonedSettled">任务真正结束后的回调，为空表示不需要</param>
    internal static async Task ObserveAbandonedAsync(Task task, CancellationRelease? release, string pluginId,
        string phase, ILogger logger, bool trackAbandonedInvocations = false, Action? abandonedSettled = null)
    {
        var observedOutcome = "Completed";
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
            observedOutcome = nameof(OperationCanceledException);
            logger.LogDebug(
                "Abandoned plugin {PluginId} {Phase} task observed cancellation after the watchdog timeout.", pluginId,
                phase);
        }
        catch (Exception ex)
        {
            observedOutcome = ex.GetType().Name;
            var errorCode = ex is FurionException failure ? FurionErrorCodes.Resolve(pluginId, failure) : null;
            logger.LogError(ex,
                "Abandoned plugin {PluginId} {Phase} task failed after the watchdog timeout. ErrorCode={ErrorCode}.",
                pluginId, phase, errorCode);
        }
        finally
        {
            release?.Release(afterGrace: false);
            if (trackAbandonedInvocations)
            {
                ReleaseAbandonedInFlight(pluginId);
            }

            abandonedSettled?.Invoke();
        }

        await FurionWatchdogObservation.AbandonedAsync(pluginId, phase, observedOutcome);
    }

    /// <summary>
    /// 放弃超时端点处理器并安排取消源释放
    /// </summary>
    /// <remarks>
    /// 取消源在处理器结束或宽限期到期时释放，二者先到先得。
    /// </remarks>
    /// <param name="handlerTask">被放弃的任务</param>
    /// <param name="timeoutSource">请求超时取消源</param>
    /// <param name="timeProvider">时间提供器，驱动宽限期</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    private static void AbandonInvocation(Task handlerTask, CancellationTokenSource timeoutSource,
        TimeProvider timeProvider, string pluginId, ILogger logger)
    {
        var phase = FurionDefaults.WatchdogInvocationPhase;
        FurionAbandonedCallbackRegistry.Record(pluginId, phase);
        RecordAbandonedInFlight(pluginId, phase, logger);

        var release = new CancellationRelease(timeoutSource, pluginId, phase, logger);
        ScheduleCancellationRelease(release, timeProvider);
        _ = ObserveAbandonedInvocationAsync(handlerTask, release, pluginId, logger);
    }

    /// <summary>
    /// 观察放弃的端点处理器并释放取消源
    /// </summary>
    /// <remarks>
    /// 处理器迟迟不结束时由宽限期释放取消源。
    /// </remarks>
    /// <param name="handlerTask">被放弃的任务</param>
    /// <param name="release">取消源释放方</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    private static async Task ObserveAbandonedInvocationAsync(Task handlerTask, CancellationRelease release,
        string pluginId, ILogger logger)
    {
        try
        {
            await ObserveInvocationAsync(handlerTask, pluginId, logger).ConfigureAwait(false);
        }
        finally
        {
            release.Release(afterGrace: false);
            ReleaseAbandonedInFlight(pluginId);
        }
    }

    /// <summary>
    /// 取消时回调异常只记录不抛
    /// </summary>
    /// <remarks>
    /// 取消在线程池执行，不阻塞调用线程。
    /// 回调未及时返回只记警告，后续处理照常推进。
    /// </remarks>
    /// <param name="source">取消源</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">阶段名</param>
    /// <param name="logger">日志记录器</param>
    internal static async Task CancelSafelyAsync(CancellationTokenSource source, string pluginId, string phase, ILogger logger)
    {
        try
        {
            var cancelTask = Task.Run(() =>
            {
                try
                {
                    source.Cancel();
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "A cancellation callback of plugin {PluginId} threw during the {Phase} phase; the timeout result is still recorded.",
                        pluginId, phase);
                }
            });

            var completed = await Task.WhenAny(cancelTask, Task.Delay(s_cancelCallbackWait)).ConfigureAwait(false);
            if (completed != cancelTask)
            {
                logger.LogWarning(
                    "A cancellation callback of plugin {PluginId} did not return within {Grace} during the {Phase} phase; the watchdog continues without waiting for it.",
                    pluginId,
                    s_cancelCallbackWait,
                    phase);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex,
                "Cancelling the {Phase} token source of plugin {PluginId} failed; the timeout result is still recorded.",
                pluginId, phase);
        }
    }

    /// <summary>
    /// 观察被放弃调用任务的结局
    /// </summary>
    /// <remarks>
    /// 迟到完成的异常只记日志并广播放弃观察事件，不转为未观察异常。
    /// </remarks>
    /// <param name="task">被放弃的任务</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="phase">阶段名，默认端点调用阶段</param>
    internal static async Task ObserveInvocationAsync(Task task, string pluginId, ILogger logger,
        string phase = FurionDefaults.WatchdogInvocationPhase)
    {
        var observedOutcome = "Completed";
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
            observedOutcome = nameof(OperationCanceledException);
            logger.LogDebug("Abandoned plugin {PluginId} handler observed cancellation after the invocation timeout.",
                pluginId);
        }
        catch (Exception ex)
        {
            observedOutcome = ex.GetType().Name;
            var errorCode = ex is FurionException failure ? FurionErrorCodes.Resolve(pluginId, failure) : "none";
            if (ex is ObjectDisposedException or InvalidOperationException or IOException)
            {
                logger.LogDebug(ex,
                    "Abandoned plugin {PluginId} handler finished after its request scope or response was released. ErrorCode={ErrorCode}.",
                    pluginId, errorCode);
            }
            else
            {
                logger.LogWarning(ex,
                    "Abandoned plugin {PluginId} handler failed after the invocation timeout. ErrorCode={ErrorCode}.",
                    pluginId, errorCode);
            }
        }

        await FurionWatchdogObservation.AbandonedAsync(pluginId, phase, observedOutcome);
    }

    /// <summary>
    /// 一次事件处理器投递
    /// </summary>
    /// <param name="Handler">事件处理器</param>
    /// <param name="AmbientTenant">发布方租户</param>
    /// <param name="TenantScope">租户切换点</param>
    /// <param name="Token">本次投递的取消令牌</param>
    private readonly record struct EventHandlerInvocation(Func<CancellationToken, Task> Handler, FurionTenantIdentity? AmbientTenant, IFurionTenantScope? TenantScope, CancellationToken Token)
    {
        /// <summary>
        /// 在回调上下文里执行处理器
        /// </summary>
        public Task InvokeAsync()
        {
            var handler = Handler;
            var ambientTenant = AmbientTenant;
            var tenantScope = TenantScope;
            var token = Token;
            return FurionPluginCallbackContext.RunAsync(() => InvokeHandlerWithTenantAsync(handler, ambientTenant, tenantScope, token));
        }
    }

    /// <summary>
    /// 一次端点处理器启动
    /// </summary>
    /// <param name="Invoke">被守卫的请求处理委托</param>
    /// <param name="PluginId">归属插件标识</param>
    /// <param name="TimeProvider">时钟</param>
    /// <param name="Started">首个 await 到达信号</param>
    private readonly record struct HttpHandlerStart(Func<Task> Invoke, string PluginId, TimeProvider TimeProvider, int[] Started)
    {
        /// <summary>
        /// 启动处理器并记录同步段离开
        /// </summary>
        public Task Start()
        {
            var stallToken = FurionInvocationStallMonitor.Enter(PluginId, TimeProvider.GetUtcNow());
            Task inner;
            try
            {
                inner = Invoke();
                Volatile.Write(ref Started[0], 1);
            }
            finally
            {
                FurionInvocationStallMonitor.Leave(PluginId, stallToken);
            }

            return inner;
        }
    }
}
