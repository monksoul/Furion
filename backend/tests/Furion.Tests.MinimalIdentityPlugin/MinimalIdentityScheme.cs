// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests.MinimalIdentityPlugin;

/// <summary>
/// 最简身份插件的认证方式
/// </summary>
/// <remarks>
/// 固定一组验收凭据，用户名与口令都是 minimal。
/// 跳转式认证按固定地址构造挑战，回调直接签发令牌。
/// </remarks>
internal sealed class MinimalIdentityScheme : IFurionAuthenticationScheme
{
    /// <summary>
    /// 验收用户名
    /// </summary>
    public const string UserName = "minimal";

    /// <summary>
    /// 验收口令
    /// </summary>
    public const string Password = "minimal";

    /// <inheritdoc />
    public bool SupportsChallenge => true;

    /// <inheritdoc />
    public string? TokenAuthorityPluginId => null;

    /// <inheritdoc />
    public Type? LoginRequestType => typeof(MinimalCredentials);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">context 为 null 时抛出</exception>
    public async Task<FurionLoginResult?> AuthenticateAsync(FurionAuthenticationContext context, object? credentials, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (credentials is not MinimalCredentials login || !string.Equals(login.Username, UserName, StringComparison.Ordinal) || !string.Equals(login.Password, Password, StringComparison.Ordinal))
        {
            return null;
        }

        return CreateResponse(context);
    }

    /// <inheritdoc />
    public Task<Uri?> BuildChallengeUrlAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
    {
        var challenge = context.CodeChallenge ?? string.Empty;
        return Task.FromResult<Uri?>(new Uri($"https://minimal-idp.example/authorize?state={Uri.EscapeDataString(state)}&code_challenge={Uri.EscapeDataString(challenge)}&code_challenge_method=S256", UriKind.Absolute));
    }

    /// <inheritdoc />
    public Task<FurionLoginResult?> HandleCallbackAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
        => Task.FromResult<FurionLoginResult?>(string.IsNullOrEmpty(context.CodeVerifier) ? null : CreateResponse(context));

    /// <summary>
    /// 构造登录成功结果
    /// </summary>
    /// <remarks>
    /// 主体带用户名与显示名声明，登录端据此映射响应体字段。
    /// </remarks>
    /// <param name="context">认证方式上下文</param>
    /// <returns>登录成功结果</returns>
    private static FurionLoginResult CreateResponse(FurionAuthenticationContext context)
    {
        var tokens = context.HttpContext.RequestServices.GetRequiredService<MinimalIdentityTokenService>();
        var accessToken = tokens.Issue(UserName);
        var refreshToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var claims = new Claim[]
        {
            new(ClaimTypes.NameIdentifier, UserName),
            new(ClaimTypes.Name, UserName),
            new(FurionDefaults.DisplayNameClaimType, "Minimal User"),
        };
        return new FurionLoginResult(
            new ClaimsPrincipal(new ClaimsIdentity(claims, "furion")),
            new FurionTokenPair(accessToken, refreshToken, DateTimeOffset.UtcNow.AddHours(1)));
    }

    /// <summary>
    /// 登录请求携带的凭据
    /// </summary>
    /// <remarks>
    /// 登录接口反序列化此形状，用户名与口令逐项比对固定验收值。
    /// </remarks>
    /// <param name="Username">用户名</param>
    /// <param name="Password">口令</param>
    private sealed record MinimalCredentials(string Username, string Password);
}
