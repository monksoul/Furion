// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 安装随宿主一起分发的插件包
/// </summary>
/// <remarks>
/// 配置随宿主分发目录时安装其中的插件包，未配置时不安装。
/// </remarks>
[FurionModule(After = [typeof(FurionStartupModule)])]
internal sealed class FurionBundledPluginsModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;
        var options = context.Options;
        if (options.PluginHost.BundledDirectory is not null)
        {
            services.TryAddSingleton<IFurionPluginCatalog>(serviceProvider => new FurionFileSystemPluginCatalog(options.PluginHost.BundledDirectory, logger: serviceProvider.GetRequiredService<ILogger<FurionFileSystemPluginCatalog>>()));
            services.AddHostedService(serviceProvider => new FurionBundledPluginInstaller(
                options.PluginHost.BundledDirectory,
                serviceProvider.GetRequiredService<IFurionPluginRegistry>(),
                serviceProvider.GetRequiredService<ILogger<FurionBundledPluginInstaller>>()));
        }
    }
}
