// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 看门狗守卫的执行上下文流动测试
/// </summary>
/// <remarks>
/// 请求路径的插件回调必须看得到当前请求与当前活动，插件才能用原生 IHttpContextAccessor 与分布式追踪。
/// 后台路径的插件回调不得继承宿主执行上下文，宿主与请求级 AsyncLocal 不串入插件工作项。
/// </remarks>
public sealed class FurionPluginGuardContextTests
{
    /// <summary>
    /// 静默执行上下文的标记
    /// </summary>
    private static readonly AsyncLocal<string?> s_ambient = new();

    /// <summary>
    /// 请求路径的插件回调看得到当前请求、活动与宿主 AsyncLocal
    /// </summary>
    /// <returns>完成断言的任务</returns>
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
    /// 后台路径的插件回调不继承宿主执行上下文
    /// </summary>
    /// <returns>完成断言的任务</returns>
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
    /// 生命周期回调不继承宿主执行上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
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
