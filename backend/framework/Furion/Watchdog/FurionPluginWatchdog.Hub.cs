// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Watchdog;

/// <summary>
/// 插件看门狗的 hub 调用限时面
/// </summary>
/// <remarks>
/// 看门狗限制插件代码的运行时长。
/// hub 方法由插件编写，每次调用单独限时。
/// 超时只失败本次调用，不中止承载的长连接。
/// </remarks>
internal static partial class FurionPluginWatchdog
{
    /// <summary>
    /// 限时运行一次 hub 方法并取回结果
    /// </summary>
    /// <remarks>
    /// 插件方法内可见当前请求、<see cref="Activity" /> 与租户。
    /// 超时只放弃本次调用，不中止承载的连接。
    /// </remarks>
    /// <param name="callback">hub 方法调用的回调</param>
    /// <param name="call">调用描述</param>
    /// <returns>hub 方法返回值</returns>
    /// <exception cref="ArgumentNullException">回调为空或调用描述必填项为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或阶段为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时非正数时抛出</exception>
    /// <exception cref="OperationCanceledException">宿主取消令牌触发时抛出</exception>
    /// <exception cref="Exception">限时内插件方法抛出的异常原样抛回</exception>
    /// <exception cref="FurionPluginOperationException">插件方法超过限时上限时抛出</exception>
    public static async Task<object?> RunHubInvocationAsync(Func<Task<object?>> callback, FurionPluginGuardCall call)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ValidateCall(call);

        var started = call.TimeProvider.GetTimestamp();
        object? result = null;
        var linked = CancellationTokenSource.CreateLinkedTokenSource(call.CancellationToken);
        Task invocationTask;
        try
        {
            invocationTask = Task.Run(
                () => FurionPluginCallbackContext.RunAsync(async () => result = await callback().ConfigureAwait(false)),
                linked.Token);
        }
        catch (Exception)
        {
            linked.Dispose();
            throw;
        }

        if (await WaitWithinHubTimeoutAsync(invocationTask, call, linked.Token).ConfigureAwait(false))
        {
            linked.Dispose();
            await invocationTask.ConfigureAwait(false);
            return result;
        }

        if (call.CancellationToken.IsCancellationRequested)
        {
            _ = ObserveInvocationAsync(invocationTask, call.PluginId, call.Logger, call.Phase);
            linked.Dispose();
            throw new OperationCanceledException(call.CancellationToken);
        }

        await CancelSafelyAsync(linked, call.PluginId, call.Phase, call.Logger).ConfigureAwait(false);
        Abandon(invocationTask, linked, call.TimeProvider, call.PluginId, call.Phase, call.Logger);
        await FurionWatchdogObservation.TimeoutAsync(call.PluginId, call.Phase, call.Timeout, call.TimeProvider.GetElapsedTime(started), FurionWatchdogDisposition.Canceled, resourcesReleased: false).ConfigureAwait(false);
        call.Logger.LogWarning("Plugin {PluginId} {Phase} exceeded the timeout of {Timeout} and was abandoned.", call.PluginId, call.Phase, call.Timeout);
        throw FurionPluginOperationException.WatchdogTimeout(call.PluginId, call.Phase, call.Timeout);
    }

    /// <summary>
    /// 限时等待 hub 调用完成
    /// </summary>
    /// <remarks>
    /// 宿主取消令牌触发时返回假。
    /// </remarks>
    /// <param name="invocationTask">hub 方法调用任务</param>
    /// <param name="call">调用描述</param>
    /// <param name="cancellationToken">链接后的取消令牌</param>
    /// <returns>限时内结束返回真，超时或取消返回假</returns>
    private static async Task<bool> WaitWithinHubTimeoutAsync(Task invocationTask,
        FurionPluginGuardCall call, CancellationToken cancellationToken)
    {
        var completion = WaitWithinTimeoutAsync(invocationTask, call.Timeout, call.TimeProvider);
        if (!cancellationToken.CanBeCanceled)
        {
            return await completion.ConfigureAwait(false);
        }

        var canceled = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        var finished = await Task.WhenAny(completion, canceled).ConfigureAwait(false);
        if (finished == canceled)
        {
            _ = completion;
            return false;
        }

        return await completion.ConfigureAwait(false);
    }
}
