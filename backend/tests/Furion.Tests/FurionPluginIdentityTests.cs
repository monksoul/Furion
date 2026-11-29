// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件身份对象的基础行为测试
/// </summary>
/// <remarks>
/// 构造参数为空时抛参数异常。
/// 已安装状态与清单跟随注册记录变化。
/// </remarks>
public sealed class FurionPluginIdentityTests
{
    /// <summary>
    /// 构建插件身份
    /// </summary>
    /// <param name="testContext">注册中心上下文</param>
    /// <param name="pluginId">插件标识，默认 demo</param>
    /// <returns>插件身份</returns>
    private static FurionPluginIdentity CreateIdentity(RegistryTestContext testContext, string pluginId = "demo")
        => new(pluginId, testContext.Registry);

    /// <summary>
    /// 验证构造参数校验
    /// </summary>
    [Test]
    public async Task Constructor_NullArguments_ThrowsExceptions()
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(() => { new FurionPluginIdentity(" ", testContext.Registry); }).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => { new FurionPluginIdentity("demo", null!); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("registry");
    }

    /// <summary>
    /// 验证后端前缀不含 basePath，前端前缀包含 basePath
    /// </summary>
    [Test]
    public async Task FrontendPrefix_IncludesBasePathWhilePublicPrefixDoesNot()
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Frontend = new FurionPluginFrontend
            {
                Path = "wwwroot",
                Entry = "index.html",
                BasePath = "app"
            }
        };

        await testContext.InstallAsync(manifest);
        var identity = CreateIdentity(testContext);

        await Assert.That(identity.BasePath).IsEqualTo("app");
        await Assert.That(identity.PublicPrefix).IsEqualTo("/furion/demo");
        await Assert.That(identity.FrontendPrefix).IsEqualTo("/furion/demo/app");
    }

    /// <summary>
    /// 验证大脑身份与未安装身份的基础属性
    /// </summary>
    [Test]
    public async Task IsInstalledAndManifest_ReflectRegistryState()
    {
        using var testContext = new RegistryTestContext();

        var brain = CreateIdentity(testContext, FurionDefaults.BrainId);
        await Assert.That(brain.PluginId).IsEqualTo(FurionDefaults.BrainId);
        await Assert.That(brain.IsInstalled).IsTrue();
        await Assert.That(brain.Manifest).IsNull();

        var missing = CreateIdentity(testContext, "missing");
        await Assert.That(missing.IsInstalled).IsFalse();
        await Assert.That(missing.Manifest).IsNull();

        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));
        var demo = CreateIdentity(testContext);
        await Assert.That(demo.IsInstalled).IsTrue();
        await Assert.That(demo.Manifest!.Version).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证身份提供器按宿主配置的路由前缀拼公开前缀
    /// </summary>
    [Test]
    public async Task Provider_UsesConfiguredRoutePrefix()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));
        using var services = new ServiceCollection()
            .AddSingleton<IFurionPluginRegistry>(testContext.Registry)
            .BuildServiceProvider();
        var provider = new FurionPluginIdentityProvider(services, new FurionOptions { RoutePrefix = "/hub" });

        var identity = provider.Get("demo");

        await Assert.That(identity.PublicPrefix).IsEqualTo("/hub/demo");
        await Assert.That(identity.FrontendPrefix).IsEqualTo("/hub/demo");
    }
}
