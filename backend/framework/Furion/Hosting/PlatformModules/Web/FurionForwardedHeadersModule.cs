// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 按转发头还原客户端地址与协议
/// </summary>
/// <remarks>
/// 反向代理部署下必须还原转发头，否则 IP 限流与 Cookie 的 Secure 会失真。
/// 可信来源取原生转发头选项，默认只信任本机回环。
/// 关闭转发头信任开关后不挂载转发头中间件。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionRateLimiterModule), typeof(FurionRequestSignatureModule), typeof(FurionAuthenticationModule), typeof(FurionStartupModule)])]
internal sealed class FurionForwardedHeadersModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var forwardedHeaders = context.Options.RequestSecurity.ForwardedHeaders;
        context.Services.AddOptions<ForwardedHeadersOptions>()
            .Configure(forwarded => forwarded.ForwardedHeaders = forwardedHeaders);
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        if (context.Options.RequestSecurity.HonorForwardedHeaders)
        {
            context.App.UseForwardedHeaders();
        }
    }
}
