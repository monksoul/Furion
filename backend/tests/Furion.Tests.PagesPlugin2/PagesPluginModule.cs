// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Tests.PagesPlugin2;

/// <summary>
/// 页面验收插件模块
/// </summary>
/// <remarks>
/// 注册页面代码后置所需的按请求作用域服务。
/// </remarks>
public sealed class PagesPluginModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddScoped<IPagesPluginScopedService, PagesPluginScopedService>();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
    }
}
