// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件受限服务视图的边界与枚举包装测试
/// </summary>
/// <remarks>
/// 视图自身就是 IServiceProviderIsService 与 IServiceProviderIsKeyedService 的实现。
/// IsService 与 GetService 必须对同一批探测类型给出一致答案，跨插件视图也必须一致。
/// </remarks>
public sealed class FurionPluginServiceScopeBoundaryTests
{
    /// <summary>
    /// 枚举包装返回视图自身且与服务解析判定一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnumerationWrappers_Are_SelfConsistent(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        using var host = BuildHost();
        using var own = new ServiceCollection().AddSingleton<OwnPluginProbe>().BuildServiceProvider();
        var view = new FurionPluginServiceScope("alpha", () => own, host);

        await Assert.That(view.GetService(typeof(IServiceProviderIsService))).IsSameReferenceAs(view);
        await Assert.That(view.GetService(typeof(IServiceProviderIsKeyedService))).IsSameReferenceAs(view);
        await Assert.That(view.IsService(typeof(IServiceProviderIsService))).IsTrue();
        await Assert.That(view.IsService(typeof(IServiceProviderIsKeyedService))).IsTrue();
        await Assert.That(view.IsService(typeof(IServiceScopeFactory))).IsTrue();
        await Assert.That(view.GetService(typeof(IServiceScopeFactory))).IsNotNull();

        var probes = new[]
        {
            typeof(OwnPluginProbe),
            typeof(ILoggerFactory),
            typeof(IConfiguration),
            typeof(IServiceProviderIsService),
            typeof(IServiceProviderIsKeyedService),
            typeof(FurionPluginServiceScopeBoundaryTests)
        };
        foreach (var probe in probes)
        {
            var resolvable = view.GetService(probe) is not null;
            await Assert.That(view.IsService(probe)).IsEqualTo(resolvable).Because($"{probe.Name} must agree between IsService and GetService.");
        }
    }

    /// <summary>
    /// 跨插件视图解析同一宿主框架面时答案一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CrossPluginViews_ResolveSameFrameworkSurfaceConsistently(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        using var host = BuildHost();
        using var emptyOwn = new ServiceCollection().BuildServiceProvider();
        var alpha = new FurionPluginServiceScope("alpha", () => emptyOwn, host);
        var beta = new FurionPluginServiceScope("beta", () => emptyOwn, host);

        foreach (var probe in new[] { typeof(ILoggerFactory), typeof(IConfiguration), typeof(IServiceProviderIsService) })
        {
            await Assert.That(alpha.IsService(probe)).IsEqualTo(beta.IsService(probe)).Because($"{probe.Name} must be judged identically for every plugin view.");
            await Assert.That(alpha.GetService(probe) is not null).IsEqualTo(beta.GetService(probe) is not null);
        }
    }

    /// <summary>
    /// 构造带框架服务的宿主容器
    /// </summary>
    /// <returns>宿主服务提供者</returns>
    private static ServiceProvider BuildHost() =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .BuildServiceProvider();

    /// <summary>
    /// 插件自有服务探针
    /// </summary>
    private sealed class OwnPluginProbe;
}
