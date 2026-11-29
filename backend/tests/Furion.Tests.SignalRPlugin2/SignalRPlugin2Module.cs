// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Tests.SignalRPlugin2;

/// <summary>
/// 注册同名 hub 并验证两个插件互不覆盖的模块
/// </summary>
/// <remarks>
/// hub 类型名和路由与第一个探针插件完全相同。
/// 每个插件各用自己的挂载位置，两边的映射不会互相覆盖。
/// </remarks>
public sealed class SignalRPlugin2Module : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<SignalRPushService>();
        context.Services.AddSignalR();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapHub<SpikeHub>("/chat");
    }
}
