// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 看门狗守卫的执行上下文流动测试
/// </summary>
/// <remarks>
/// 请求路径的插件回调能看到当前请求与当前活动。
/// 后台路径的插件回调不继承宿主执行上下文，宿主与请求级值不串入插件工作项。
/// </remarks>
public sealed class FurionPluginGuardContextTests
{
    /// <summary>
    /// 观测上下文流动的异步本地值
    /// </summary>
    private static readonly AsyncLocal<string?> s_ambient = new();

    /// <summary>
    /// 验证请求路径回调能看到请求、活动与宿主异步本地值
    /// </summary>
    [Test]
    public async Task RequestBoundCall_SeesHttpContextActivityAndAmbientValue()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        s_ambient.Value = "request-marker";
        using var activity = new Activity("furion.guard.probe").Start();

        var call = FurionPluginBoundaryCall.Create(services, accessor.HttpContext, "probe-plugin", NullLogger.Instance, FurionDefaults.WatchdogInvocationPhase);
        var (outcome, observed) = await FurionPluginWatchdog.GuardResultAsync(
            async _ =>
            {
                await Task.Yield();
                return (
                    HasContext: accessor.HttpContext is not null,
                    ActivityId: Activity.Current?.Id,
                    Ambient: s_ambient.Value);
            },
            call);

        await Assert.That(outcome.Succeeded).IsTrue();
        await Assert.That(observed.HasContext).IsTrue().Because("a request-bound plugin callback must see the current HttpContext");
        await Assert.That(observed.ActivityId).IsEqualTo(activity.Id);
        await Assert.That(observed.Ambient).IsEqualTo("request-marker");
    }

    /// <summary>
    /// 验证后台路径回调不继承宿主执行上下文
    /// </summary>
    [Test]
    public async Task BackgroundCall_DoesNotInheritHostExecutionContext()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        s_ambient.Value = "background-marker";

        var call = FurionPluginBoundaryCall.Create(services, null, "probe-plugin", NullLogger.Instance, FurionDefaults.WatchdogStartupPhase);
        var (outcome, observed) = await FurionPluginWatchdog.GuardResultAsync(
            _ => Task.FromResult((HasContext: accessor.HttpContext is not null, Ambient: s_ambient.Value)),
            call);

        await Assert.That(outcome.Succeeded).IsTrue();
        await Assert.That(observed.HasContext).IsFalse().Because("a background plugin callback must not inherit the request HttpContext");
        await Assert.That(observed.Ambient).IsNull();
    }

    /// <summary>
    /// 验证生命周期回调不继承宿主执行上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LifecycleCall_DoesNotInheritHostExecutionContext(CancellationToken cancellationToken)
    {
        s_ambient.Value = "lifecycle-marker";
        string? observed = "unset";

        await FurionPluginWatchdog.RunLifecycleAsync(
            _ =>
            {
                observed = s_ambient.Value;
                return Task.CompletedTask;
            },
            TimeSpan.FromSeconds(5),
            "probe-plugin",
            FurionDefaults.WatchdogStartupPhase,
            NullLogger.Instance,
            TimeProvider.System,
            cancellationToken);

        await Assert.That(observed).IsNull();
    }
}
