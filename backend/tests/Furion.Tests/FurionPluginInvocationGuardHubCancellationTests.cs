// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// hub 调用守卫取消与超时的测试
/// </summary>
/// <remarks>
/// 宿主取消令牌触发时守卫放弃在飞调用并抛回取消。
/// 超时仍按看门狗超时码失败。
/// </remarks>
public sealed class FurionPluginInvocationGuardHubCancellationTests
{
    /// <summary>
    /// 验证宿主取消令牌触发时抛回取消而不等超时
    /// </summary>
    [Test]
    public async Task RunHubInvocationAsync_CallerCancels_ThrowsOperationCanceledException()
    {
        using var cancellation = new CancellationTokenSource();
        var call = CreateCall("hub-cancel", TimeSpan.FromSeconds(2), cancellation.Token);
        var pending = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));
        var stopwatch = Stopwatch.StartNew();

        var exception = (await Assert.That(async () => await FurionPluginWatchdog.RunHubInvocationAsync(() => pending.Task, call)).ThrowsExactly<OperationCanceledException>())!;

        stopwatch.Stop();
        pending.TrySetResult(null);
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(1.5));
        await Assert.That(exception).IsNotNull();
    }

    /// <summary>
    /// 验证超时按看门狗超时码失败
    /// </summary>
    [Test]
    public async Task RunHubInvocationAsync_Timeout_ThrowsWatchdogTimeout()
    {
        var call = CreateCall("hub-timeout", TimeSpan.FromMilliseconds(100), CancellationToken.None);
        var pending = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

        var exception = (await Assert.That(async () => await FurionPluginWatchdog.RunHubInvocationAsync(() => pending.Task, call)).ThrowsExactly<FurionPluginOperationException>())!;

        pending.TrySetResult(null);
        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
    }

    /// <summary>
    /// 验证限时内完成时返回插件方法结果
    /// </summary>
    [Test]
    public async Task RunHubInvocationAsync_CompletesInTime_ReturnsResult()
    {
        var call = CreateCall("hub-complete", TimeSpan.FromSeconds(5), CancellationToken.None);

        var result = await FurionPluginWatchdog.RunHubInvocationAsync(() => Task.FromResult<object?>("ok"), call);

        await Assert.That(result).IsEqualTo("ok");
    }

    /// <summary>
    /// 构造 hub 调用描述
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="timeout">单次调用限时</param>
    /// <param name="cancellationToken">宿主取消令牌</param>
    /// <returns>调用描述</returns>
    private static FurionPluginGuardCall CreateCall(string pluginId, TimeSpan timeout, CancellationToken cancellationToken) =>
        new(pluginId, FurionDefaults.WatchdogHubPhase, timeout, NullLogger.Instance, TimeProvider.System,
            CancellationToken: cancellationToken);
}
