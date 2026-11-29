// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 大脑装配在开启依赖注入构建校验与作用域校验时仍然可用
/// </summary>
/// <remarks>
/// 校验开启后容器在构建期检查全部注册能否构造，并在解析作用域服务时检查是否从根容器解析。
/// </remarks>
public sealed class FurionHostValidationTests
{
    /// <summary>
    /// 验证宿主图通过 ValidateOnBuild 与 ValidateScopes，且核心服务可按作用域解析
    /// </summary>
    [Test]
    public async Task HostGraph_PassesBuildAndScopeValidation()
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = contentRoot,
            EnvironmentName = "Development"
        });
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });
        builder.AddFurion(options =>
        {
            options.Modules.LogOrderEnabled = false;
            options.PluginHost.DeveloperScanEnabled = false;
            options.PluginHost.DeveloperDirectory = null;
        });
        builder.Logging.ClearProviders();

        var app = builder.Build();
        app.UseFurion();

        try
        {
            using var scope = app.Services.CreateScope();
            await Assert.That(scope.ServiceProvider.GetService<IFurionPluginRegistry>()).IsNotNull();
            await Assert.That(scope.ServiceProvider.GetService<IFurionEventBus>()).IsNotNull();
            await Assert.That(scope.ServiceProvider.GetService<IFurionPluginAdministration>()).IsNotNull();
        }
        finally
        {
            await app.DisposeAsync();
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
