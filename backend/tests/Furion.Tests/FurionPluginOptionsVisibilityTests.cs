// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 插件可见选项生效值的测试
/// </summary>
/// <remarks>
/// 宿主配置的模块选项与运行时配置选项都要能被插件解析到。
/// </remarks>
public sealed class FurionPluginOptionsVisibilityTests
{
    /// <summary>
    /// 模块选项与宿主大脑配置一致
    /// </summary>
    [Test]
    public async Task ModuleOptions_ReflectHostConfiguration()
    {
        using var host = TestHelpers.CreateApp(configure: options =>
        {
            options.Modules.Assemblies = ["Furion.Tests"];
            options.Modules.LogOrderEnabled = true;
        });

        var options = host.App.Services.GetRequiredService<IOptions<FurionModuleOptions>>().Value;

        await Assert.That(options.Assemblies).IsEquivalentTo(["Furion.Tests"], CollectionOrdering.Matching);
        await Assert.That(options.LogOrderEnabled).IsTrue();
    }

    /// <summary>
    /// 运行时配置选项与宿主生效的保存方式一致
    /// </summary>
    [Test]
    public async Task ConfigurationOptions_ReflectEffectivePersistence()
    {
        using var host = TestHelpers.CreateApp();

        var options = host.App.Services.GetRequiredService<IOptions<FurionConfigurationOptions>>().Value;

        await Assert.That(options.Persistence).IsEqualTo(FurionConfigurationPersistence.File);
    }

    /// <summary>
    /// 宿主把保存方式设为只留内存时插件解析到内存档
    /// </summary>
    [Test]
    public async Task ConfigurationOptions_MemoryPersistence_IsVisible()
    {
        var root = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, EnvironmentName = "Test" });
        builder.Configuration.AddFurionConfiguration(new FurionConfigurationOptions { Persistence = FurionConfigurationPersistence.Memory });
        builder.AddFurion();
        using var app = builder.Build();

        var options = app.Services.GetRequiredService<IOptions<FurionConfigurationOptions>>().Value;

        await Assert.That(options.Persistence).IsEqualTo(FurionConfigurationPersistence.Memory);
    }
}
