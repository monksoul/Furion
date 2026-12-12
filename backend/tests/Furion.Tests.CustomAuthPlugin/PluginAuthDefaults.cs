// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;

namespace Furion.Tests.CustomAuthPlugin;

/// <summary>
/// 插件身份验证常量与 JWT 参数
/// </summary>
internal static class PluginAuthDefaults
{
    /// <summary>
    /// <c>Cookie</c> 名称
    /// </summary>
    internal const string CookieName = "furion-plugin-cookie";

    /// <summary>
    /// <c>JWT</c> 签发者
    /// </summary>
    internal const string Issuer = "furion-plugin-auth";

    /// <summary>
    /// <c>JWT</c> 受众
    /// </summary>
    internal const string Audience = "furion-plugin-auth-tests";

    /// <summary>
    /// <c>JWT</c> 签名密钥
    /// </summary>
    private const string SigningKey = "furion-plugin-auth-signing-key-32bytes!";

    /// <summary>
    /// <c>JWT</c> 签名密钥对象
    /// </summary>
    internal static readonly SymmetricSecurityKey Key = new(Encoding.UTF8.GetBytes(SigningKey));

    /// <summary>
    /// <c>JWT</c> 签名凭据
    /// </summary>
    internal static readonly SigningCredentials SigningCredentials = new(Key, SecurityAlgorithms.HmacSha256);

    /// <summary>
    /// <c>JWT</c> 校验参数
    /// </summary>
    internal static readonly TokenValidationParameters ValidationParameters = new()
    {
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = Key,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };

    /// <summary>
    /// 创建 <c>JWT</c>
    /// </summary>
    /// <param name="userName">用户名</param>
    /// <returns><c>JWT</c> 字符串</returns>
    internal static string CreateToken(string userName)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity([new Claim(ClaimTypes.Name, userName)]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = SigningCredentials
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    /// <summary>
    /// 校验 <c>JWT</c> 并读取用户名
    /// </summary>
    /// <param name="token"><c>JWT</c> 字符串</param>
    /// <returns>校验通过返回用户名，否则返回空</returns>
    internal static async Task<string?> ValidateTokenAsync(string token)
    {
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token, ValidationParameters);
        return validation.IsValid ? validation.ClaimsIdentity?.Name : null;
    }

    /// <summary>
    /// 读取请求中的用户名
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>用户名</returns>
    internal static string UserName(HttpContext context)
    {
        var userName = context.Request.Query["user"].ToString();
        return string.IsNullOrWhiteSpace(userName) ? "plugin-user" : userName;
    }
}
