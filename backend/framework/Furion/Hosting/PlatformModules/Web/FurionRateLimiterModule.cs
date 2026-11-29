// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.RateLimiting;
using System.Threading.RateLimiting;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 按客户端 IP 限制请求次数
/// </summary>
/// <remarks>
/// 登录、挑战与回调端点用 IpRateLimitPolicy，刷新令牌端点用更宽松的 RefreshRateLimitPolicy。
/// 超过上限返回 429，预检请求不占额度，开关与阈值取 <see cref="FurionRequestSecurityOptions" />。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionCorsModule)], Before = [typeof(FurionAuthenticationModule)])]
internal sealed class FurionRateLimiterModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var options = context.Options;
        if (!options.RequestSecurity.IpRateLimitEnabled)
        {
            return;
        }

        context.Services.AddKeyedSingleton<FurionIpRateLimiter>(FurionDefaults.IpRateLimitPolicy, static (serviceProvider, _) =>
        {
            var security = serviceProvider.GetRequiredService<FurionOptions>().RequestSecurity;
            return new FurionIpRateLimiter(
                security.IpRateLimitPermitLimit,
                security.IpRateLimitWindow,
                serviceProvider.GetRequiredService<IHttpContextAccessor>(),
                serviceProvider.GetService<TimeProvider>(),
                security.IpRateLimitMaxTrackedClients,
                security.IpRateLimitSweepBudget);
        });
        context.Services.AddKeyedSingleton<FurionIpRateLimiter>(FurionDefaults.RefreshRateLimitPolicy, static (serviceProvider, _) =>
        {
            var security = serviceProvider.GetRequiredService<FurionOptions>().RequestSecurity;
            return new FurionIpRateLimiter(
                security.RefreshRateLimitPermitLimit,
                security.RefreshRateLimitWindow,
                serviceProvider.GetRequiredService<IHttpContextAccessor>(),
                serviceProvider.GetService<TimeProvider>(),
                security.IpRateLimitMaxTrackedClients,
                security.IpRateLimitSweepBudget);
        });

        context.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy<string>(FurionDefaults.IpRateLimitPolicy, httpContext =>
                RateLimitPartition.Get(
                    "ip",
                    _ => httpContext.RequestServices.GetRequiredKeyedService<FurionIpRateLimiter>(FurionDefaults.IpRateLimitPolicy)));
            limiter.AddPolicy<string>(FurionDefaults.RefreshRateLimitPolicy, httpContext =>
                RateLimitPartition.Get(
                    "ip",
                    _ => httpContext.RequestServices.GetRequiredKeyedService<FurionIpRateLimiter>(FurionDefaults.RefreshRateLimitPolicy)));
        });
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        if (context.Options.RequestSecurity.IpRateLimitEnabled)
        {
            context.App.UseRateLimiter();
        }
    }
}
