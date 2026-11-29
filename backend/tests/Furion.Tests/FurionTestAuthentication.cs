// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace Furion.Tests;

/// <summary>
/// 单元测试使用的令牌认证方案
/// </summary>
/// <remarks>
/// 令牌取值为 <see cref="RejectedToken"/> 时认证失败，其余非空令牌认证成功。
/// 完整性验签要求令牌先经认证方案确认。
/// 代替真实认证插件。
/// </remarks>
internal static class FurionTestAuthentication
{
    /// <summary>
    /// 认证被拒的令牌取值
    /// </summary>
    internal const string RejectedToken = "rejected-token";

    /// <summary>
    /// 创建只含认证服务的服务提供程序
    /// </summary>
    /// <returns>带 FurionBearer 方案的服务提供程序</returns>
    internal static IServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthentication(FurionDefaults.BearerAuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, StubHandler>(FurionDefaults.BearerAuthenticationScheme, _ => { });
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 接受任意非空令牌的认证处理器
    /// </summary>
    /// <param name="options">方案选项</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <param name="encoder">URL 编码器</param>
    private sealed class StubHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory loggerFactory, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
    {
        /// <inheritdoc />
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var header = Request.Headers.Authorization.ToString();
            var token = header.StartsWith(FurionDefaults.BearerPrefix, StringComparison.OrdinalIgnoreCase)
                ? header[FurionDefaults.BearerPrefix.Length..].Trim()
                : string.Empty;
            if (token.Length == 0 || string.Equals(token, RejectedToken, StringComparison.Ordinal))
            {
                return Task.FromResult(AuthenticateResult.Fail("The test token is not an authenticated session."));
            }

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, token)], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
