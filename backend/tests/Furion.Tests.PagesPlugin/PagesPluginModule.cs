// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Furion.Tests.PagesPlugin.Rcl.Pages;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.CompilerServices;

namespace Furion.Tests.PagesPlugin;

/// <summary>
/// 页面验收插件模块
/// </summary>
/// <remarks>
/// 注册按请求作用域服务，映射数据端点并加载 RCL 页面模型。
/// </remarks>
public sealed class PagesPluginModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddScoped<IPagesPluginScopedService, PagesPluginScopedService>();
        RuntimeHelpers.RunClassConstructor(typeof(RclModel).TypeHandle);
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("/blazor-data", static () => "blazor-wasm-api");
    }
}
