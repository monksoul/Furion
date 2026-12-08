// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 校验声明了完整性保护的请求
/// </summary>
/// <remarks>
/// 端点声明 <c>integrity</c> 时用 HMAC-SHA256 校验签名。
/// 令牌必须是认证方案确认的有效会话，否则验签不通过。
/// 被改动过、重复发送或令牌无效的请求都会被拒绝。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionCoreServicesModule), typeof(FurionRequestServicesModule), typeof(FurionAuthenticationModule)], Before = [typeof(FurionStartupModule), typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionRequestSignatureModule : IFurionModule
{
    /// <inheritdoc />
    /// <exception cref="FurionStartupRefusedException">关闭请求签名校验时抛出</exception>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        if (!context.Options.RequestSecurity.RequireSignature)
        {
            throw new FurionStartupRefusedException(
                "Furion:RequestSecurity:RequireSignature is disabled",
                "Request signature verification must stay enabled. Remove the integrity declarations from the endpoints that must not be signed.");
        }

        context.Services.TryAddSingleton(static serviceProvider => new FurionRequestSignatureNonceStore(
            new FurionRequestNonceStore(serviceProvider.GetService<TimeProvider>(), serviceProvider.GetService<FurionOptions>())));
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseMiddleware<FurionRequestSignatureMiddleware>();
    }
}
