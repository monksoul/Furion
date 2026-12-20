// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件特权面边界测试
/// </summary>
/// <remarks>
/// 根前端插件能拿到宿主平台服务，但拿不到插件管理面。
/// 只有管理控制台槽位的插件能装卸、启停与诊断其他插件。
/// </remarks>
public sealed class FurionPluginPrivilegeBoundaryTests
{
    /// <summary>
    /// 验证根前端插件拿不到插件管理面
    /// </summary>
    [Test]
    public async Task RootScope_CannotResolvePluginAdministration()
    {
        using var app = BuildHost();
        using var own = new ServiceCollection().BuildServiceProvider();
        var scope = new FurionPluginServiceScope(
            "root-ui",
            () => own,
            app.Services,
            grantHostPlatformServices: true,
            grantPluginAdministration: false);

        await Assert.That(scope.GetService(typeof(IFurionPluginAdministration))).IsNull();
        await Assert.That(scope.GetService(typeof(IFurionPackageTrustStore))).IsNull();
        await Assert.That(scope.GetService(typeof(IFurionHostLifecycle))).IsNull();
        await Assert.That(scope.GetService(typeof(IFurionConfigurationAdministration))).IsNull();
        await Assert.That(scope.GetService(typeof(IFurionPluginConfigurationAdministration))).IsNull();
        await Assert.That(scope.GetService(typeof(IFurionLogBuffer))).IsNull();
        await Assert.That(scope.GetService(typeof(IFurionEventBuffer))).IsNull();
        await Assert.That(scope.GetService(typeof(ILoggerFactory))).IsNotNull();
    }

    /// <summary>
    /// 验证管理控制台插件能拿到插件管理面
    /// </summary>
    [Test]
    public async Task AdminScope_CanResolvePluginAdministration()
    {
        using var app = BuildHost();
        using var own = new ServiceCollection().BuildServiceProvider();
        var scope = new FurionPluginServiceScope(
            "furion-sandbox",
            () => own,
            app.Services,
            grantHostPlatformServices: true,
            grantPluginAdministration: true);

        await Assert.That(scope.GetService(typeof(IFurionPluginAdministration))).IsNotNull();
        await Assert.That(scope.GetService(typeof(IFurionPackageTrustStore))).IsNotNull();
        await Assert.That(scope.GetService(typeof(IFurionHostLifecycle))).IsNotNull();
        await Assert.That(scope.GetService(typeof(IFurionConfigurationAdministration))).IsNotNull();
        await Assert.That(scope.GetService(typeof(IFurionPluginConfigurationAdministration))).IsNotNull();
        await Assert.That(scope.GetService(typeof(IFurionLogBuffer))).IsNotNull();
        await Assert.That(scope.GetService(typeof(IFurionEventBuffer))).IsNotNull();
    }

    /// <summary>
    /// 构建已装配大脑的宿主
    /// </summary>
    /// <returns>已构建未启动的宿主</returns>
    private static WebApplication BuildHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        return builder.Build();
    }
}
