// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Cors.Infrastructure;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把宿主原生 CORS 中间件放到授权之前
/// </summary>
/// <remarks>
/// 插件不得注册 CORS 管线，宿主用原生 <c>AddCors</c> 配置策略。
/// 宿主注册了 CORS 服务时，预检请求先于鉴权处理。
/// 宿主未注册 CORS 服务时不做任何事。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule)], Before = [typeof(FurionAuthenticationModule), typeof(FurionAuthenticationGateModule)])]
internal sealed class FurionCorsModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var services = context.App.ApplicationServices;
        if (services.GetService<ICorsService>() is null && services.GetService<ICorsPolicyProvider>() is null)
        {
            return;
        }

        context.App.UseCors();
    }
}
