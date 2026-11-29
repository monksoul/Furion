// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Furion.Plugin1.Contracts;
using Furion.Plugin1.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Plugin1;

/// <summary>
/// 插件模块
/// </summary>
/// <remarks>
/// 服务注册入口，本插件对外暴露的服务与第三方库接入都在这里登记。
/// </remarks>
public sealed class Module : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<IGreeter, Services.Greeter>();
    }
}
