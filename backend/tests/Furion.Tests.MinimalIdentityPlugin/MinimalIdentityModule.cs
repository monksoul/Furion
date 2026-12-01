// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests.MinimalIdentityPlugin;

/// <summary>
/// 最小身份插件模块
/// </summary>
/// <remarks>
/// 只注册自签令牌服务、认证方式与认证守门，没有数据库和用户体系。
/// 认证方式按请求作用域注册。
/// </remarks>
public sealed class MinimalIdentityModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<MinimalIdentityTokenService>();
        context.Services.AddScoped<IFurionAuthenticationScheme, MinimalIdentityScheme>();
        context.Services.AddSingleton<IFurionAuthenticationGate, MinimalIdentityGate>();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
    }
}
