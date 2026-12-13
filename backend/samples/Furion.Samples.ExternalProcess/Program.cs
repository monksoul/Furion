// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

var port = Environment.GetEnvironmentVariable("MAIN_PORT") ?? "0";
var builder = WebApplication.CreateBuilder([]);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var jwtKey = Environment.GetEnvironmentVariable("FURION_SAMPLE_JWT_KEY")
    ?? "furion-sample-development-key-change-before-use";
builder.Services.AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, SampleJwtHandler>("SampleJwt", _ => { })
    .AddCookie("SampleCookie", options =>
    {
        options.Cookie.Name = "furion.sample.auth";
        options.Cookie.Path = "/";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("SampleJwt", policy => policy.AddAuthenticationSchemes("SampleJwt").RequireAuthenticatedUser())
    .AddPolicy("SampleCookie", policy => policy.AddAuthenticationSchemes("SampleCookie").RequireAuthenticatedUser());
var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Text("hello from external process sample"));

app.MapGet("/secure/jwt", (ClaimsPrincipal user) => Results.Json(new
{
    name = user.Identity?.Name,
    claims = user.Claims.Select(claim => new { claim.Type, claim.Value })
})).RequireAuthorization("SampleJwt");

app.MapGet("/secure/cookie", (ClaimsPrincipal user) => Results.Json(new
{
    name = user.Identity?.Name,
    claims = user.Claims.Select(claim => new { claim.Type, claim.Value })
})).RequireAuthorization("SampleCookie");

app.MapGet("/jwt-demo-token", (string? user) =>
{
    var name = string.IsNullOrWhiteSpace(user) ? "demo" : user;
    var descriptor = new SecurityTokenDescriptor
    {
        Issuer = "furion-sample",
        Audience = "furion-sample",
        Expires = DateTime.UtcNow.AddMinutes(5),
        Subject = new ClaimsIdentity([new Claim(ClaimTypes.Name, name)]),
        SigningCredentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            SecurityAlgorithms.HmacSha256)
    };
    return Results.Text(new JsonWebTokenHandler().CreateToken(descriptor));
}).AllowAnonymous();

app.MapGet("/cookie-login", async (HttpContext context, string? user) =>
{
    var name = string.IsNullOrWhiteSpace(user) ? "demo" : user;
    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "SampleCookie");
    await context.SignInAsync("SampleCookie", new ClaimsPrincipal(identity));
    return Results.Ok(new { name });
}).AllowAnonymous();

app.MapGet("/cookie-logout", async (HttpContext context) =>
{
    await context.SignOutAsync("SampleCookie");
    return Results.NoContent();
}).AllowAnonymous();

app.MapGet("/furion-healthz", (HttpRequest request, HttpResponse response) =>
{
    var challengeHeader = Environment.GetEnvironmentVariable("FURION_PLUGIN_CHALLENGE_HEADER");
    var responseHeader = Environment.GetEnvironmentVariable("FURION_PLUGIN_CHALLENGE_RESPONSE_HEADER");
    var token = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN");
    if (!string.IsNullOrWhiteSpace(challengeHeader)
        && !string.IsNullOrWhiteSpace(responseHeader)
        && !string.IsNullOrWhiteSpace(token)
        && request.Headers.TryGetValue(challengeHeader, out var challenge)
        && challenge.Count > 0)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(token));
        response.Headers[responseHeader] = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(challenge[0]!)));
    }

    return Results.Text("ok");
});

app.MapPost("/furion-shutdown", (HttpRequest request, IHostApplicationLifetime lifetime) =>
{
    var tokenHeader = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN_HEADER");
    var token = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN");
    if (string.IsNullOrWhiteSpace(tokenHeader)
        || string.IsNullOrWhiteSpace(token)
        || !request.Headers.TryGetValue(tokenHeader, out var provided)
        || !string.Equals(provided.ToString(), token, StringComparison.Ordinal))
    {
        return Results.Unauthorized();
    }

    _ = Task.Run(async () =>
    {
        await Task.Delay(50);
        lifetime.StopApplication();
    });
    return Results.Accepted();
});

await app.RunAsync();

/// <summary>
/// 示例 JWT 认证处理器
/// </summary>
internal sealed class SampleJwtHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    /// <summary>
    /// 令牌校验参数
    /// </summary>
    private static readonly TokenValidationParameters s_validation = new()
    {
        ValidateIssuer = true,
        ValidIssuer = "furion-sample",
        ValidateAudience = true,
        ValidAudience = "furion-sample",
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
            Environment.GetEnvironmentVariable("FURION_SAMPLE_JWT_KEY")
            ?? "furion-sample-development-key-change-before-use")),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = ClaimTypes.Name
    };

    /// <summary>
    /// 初始化示例 JWT 认证处理器
    /// </summary>
    /// <param name="options">方案选项</param>
    /// <param name="logger">日志工厂</param>
    /// <param name="encoder">URL 编码器</param>
    public SampleJwtHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(header[7..].Trim(), s_validation);
        if (!result.IsValid || result.ClaimsIdentity is null)
        {
            return AuthenticateResult.Fail("The sample JWT is invalid.");
        }

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(result.ClaimsIdentity), Scheme.Name));
    }
}
