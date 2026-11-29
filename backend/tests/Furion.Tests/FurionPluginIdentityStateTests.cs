// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件身份状态查询测试
/// </summary>
/// <remarks>
/// 插件上下文直接暴露 EventBus，不另开 Events 属性。
/// 已安装状态对宿主自身恒为真，其他插件按注册记录判断。
/// </remarks>
public sealed class FurionPluginIdentityStateTests
{
    /// <summary>
    /// 验证上下文直接提供事件总线
    /// </summary>
    [Test]
    public async Task Context_ExposesEventBusDirectly()
    {
        using var testContext = new RegistryTestContext();
        var context = CreateContext(testContext, "demo");

        await Assert.That(typeof(IFurionPluginContext).GetProperty("Events")).IsNull();
        await Assert.That(context.EventBus).IsNotNull();
    }

    /// <summary>
    /// 验证 IsInstalled 自身恒为真且他方按真实状态
    /// </summary>
    [Test]
    public async Task IsInstalled_SelfIsTrue_OthersFollowRecord()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        using var services = new ServiceCollection().BuildServiceProvider();
        var identity = new FurionPluginIdentity("demo", testContext.Registry);

        await Assert.That(identity.IsInstalled).IsTrue();
        await Assert.That(new FurionPluginIdentity("ghost", testContext.Registry).IsInstalled).IsFalse();
        await Assert.That(testContext.Registry.Find("demo")).IsNotNull();
        await Assert.That(testContext.Registry.Find("ghost")).IsNull();
    }

    /// <summary>
    /// 验证卸载后 IsInstalled 为假
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IsInstalled_AfterUninstall_IsFalse(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        using var services = new ServiceCollection().BuildServiceProvider();
        var identity = new FurionPluginIdentity("demo", testContext.Registry);
        await Assert.That(identity.IsInstalled).IsTrue();

        await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions { RemoveData = true }, cancellationToken);

        await Assert.That(identity.IsInstalled).IsFalse();
        await Assert.That(identity.Manifest).IsNull();
    }

    /// <summary>
    /// 构建插件上下文
    /// </summary>
    /// <param name="testContext">注册中心上下文</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件上下文</returns>
    private static FurionPluginContext CreateContext(RegistryTestContext testContext, string pluginId)
    {
        var installRoot = TestHelpers.CreateTempDirectory();
        var environment = new FurionPluginEnvironment(pluginId, installRoot, Path.Combine(installRoot, "data"), new ConfigurationBuilder().Build());
        return new FurionPluginContext(TestHelpers.Manifest(pluginId), testContext.Services, NullLogger.Instance, testContext.Bus, environment);
    }
}
