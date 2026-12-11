// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 认证响应数据载体的构造校验测试
/// </summary>
/// <remarks>
/// 登录结果只携带已认证的主体与令牌对，不承载用户名与角色。
/// 面向客户端的用户名与角色由独立的登录响应体承载。
/// </remarks>
public sealed class FurionAuthenticationResponseTests
{
    /// <summary>
    /// 构造测试用令牌对
    /// </summary>
    private static FurionTokenPair SampleTokens() =>
        new("access-token", "refresh-token", DateTimeOffset.UtcNow);

    /// <summary>
    /// 构造测试用已认证主体
    /// </summary>
    private static ClaimsPrincipal SamplePrincipal() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "user")], "furion"));

    /// <summary>
    /// 验证主体为空时登录结果抛出参数空异常
    /// </summary>
    [Test]
    public async Task LoginResponse_NullPrincipal_Throws()
    {
        await Assert.That(() => new FurionLoginResult(null!, SampleTokens())).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证令牌对为空时登录结果抛出参数空异常
    /// </summary>
    [Test]
    public async Task LoginResponse_NullTokens_Throws()
    {
        await Assert.That(() => new FurionLoginResult(SamplePrincipal(), null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证主体未认证时登录结果抛出参数异常
    /// </summary>
    [Test]
    public async Task LoginResponse_UnauthenticatedPrincipal_Throws()
    {
        await Assert.That(() =>
            new FurionLoginResult(new ClaimsPrincipal(new ClaimsIdentity()), SampleTokens())).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证合法参数构造登录结果并保留主体与令牌
    /// </summary>
    [Test]
    public async Task LoginResponse_ValidArguments_SetsProperties()
    {
        var tokens = SampleTokens();
        var principal = SamplePrincipal();
        var response = new FurionLoginResult(principal, tokens);

        await Assert.That(response.Principal).IsSameReferenceAs(principal);
        await Assert.That(response.Tokens).IsSameReferenceAs(tokens);
    }

    /// <summary>
    /// 验证令牌对为空时登录响应体抛出参数空异常
    /// </summary>
    [Test]
    public async Task LoginResponseBody_NullTokens_Throws()
    {
        await Assert.That(() =>
            new FurionLoginResponse(null!, "user", "display", [])).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证用户名为空白时登录响应体抛出参数异常
    /// </summary>
    [Test]
    public async Task LoginResponseBody_BlankUsername_Throws()
    {
        await Assert.That(() =>
            new FurionLoginResponse(SampleTokens(), " ", "display", [])).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证显示名为空白时登录响应体抛出参数异常
    /// </summary>
    [Test]
    public async Task LoginResponseBody_BlankDisplayName_Throws()
    {
        await Assert.That(() =>
            new FurionLoginResponse(SampleTokens(), "user", "", [])).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证角色清单为空时登录响应体抛出参数空异常
    /// </summary>
    [Test]
    public async Task LoginResponseBody_NullRoles_Throws()
    {
        await Assert.That(() =>
            new FurionLoginResponse(SampleTokens(), "user", "display", null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证合法参数构造登录响应体并保留令牌与身份字段
    /// </summary>
    [Test]
    public async Task LoginResponseBody_ValidArguments_SetsProperties()
    {
        var tokens = SampleTokens();
        var roles = new[] { "admin" };
        var response = new FurionLoginResponse(tokens, "user", "display", roles);

        await Assert.That(response.Tokens).IsSameReferenceAs(tokens);
        await Assert.That(response.Username).IsEqualTo("user");
        await Assert.That(response.DisplayName).IsEqualTo("display");
        await Assert.That(response.Roles).IsSameReferenceAs(roles);
    }

    /// <summary>
    /// 验证访问令牌或刷新令牌为空白时令牌对抛出参数异常
    /// </summary>
    /// <param name="accessToken">访问令牌</param>
    /// <param name="refreshToken">刷新令牌</param>
    [Test]
    [Arguments("", "refresh-token")]
    [Arguments("access-token", "")]
    [Arguments("  ", "refresh-token")]
    public async Task TokenPair_BlankToken_Throws(string accessToken, string refreshToken)
    {
        await Assert.That(() =>
            new FurionTokenPair(accessToken, refreshToken, DateTimeOffset.UtcNow)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证访问令牌或刷新令牌为空时令牌对抛出参数空异常
    /// </summary>
    /// <param name="accessToken">访问令牌</param>
    /// <param name="refreshToken">刷新令牌</param>
    [Test]
    [Arguments(null, "refresh-token")]
    [Arguments("access-token", null)]
    public async Task TokenPair_NullToken_Throws(string? accessToken, string? refreshToken)
    {
        await Assert.That(() =>
            new FurionTokenPair(accessToken!, refreshToken!, DateTimeOffset.UtcNow)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证合法参数构造令牌对并保留令牌与到期时刻
    /// </summary>
    [Test]
    public async Task TokenPair_ValidArguments_SetsProperties()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddHours(1);
        var pair = new FurionTokenPair("access-token", "refresh-token", expiresAt);

        await Assert.That(pair.AccessToken).IsEqualTo("access-token");
        await Assert.That(pair.RefreshToken).IsEqualTo("refresh-token");
        await Assert.That(pair.AccessTokenExpiresAtUtc).IsEqualTo(expiresAt);
        await Assert.That(pair.RefreshTokenExpiresAtUtc).IsNull();
    }

    /// <summary>
    /// 验证构造参数可设置刷新令牌到期时刻
    /// </summary>
    [Test]
    public async Task TokenPair_RefreshExpiry_IsSetByConstructor()
    {
        var accessExpiresAt = DateTimeOffset.UtcNow.AddHours(1);
        var refreshExpiresAt = DateTimeOffset.UtcNow.AddDays(7);
        var pair = new FurionTokenPair("access-token", "refresh-token", accessExpiresAt, refreshExpiresAt);

        await Assert.That(pair.AccessTokenExpiresAtUtc).IsEqualTo(accessExpiresAt);
        await Assert.That(pair.RefreshTokenExpiresAtUtc).IsEqualTo(refreshExpiresAt);
    }

    /// <summary>
    /// 验证角色清单为空时当前用户响应抛出参数空异常
    /// </summary>
    [Test]
    public async Task CurrentUserResponse_NullRoles_Throws()
    {
        await Assert.That(() =>
            new FurionCurrentUserResponse("id", "user", "display", "email", null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证缺声明字段构造当前用户响应时对应项为空并保留角色
    /// </summary>
    [Test]
    public async Task CurrentUserResponse_MissingClaims_LeavesFieldsNull()
    {
        var roles = Array.Empty<string>();
        var response = new FurionCurrentUserResponse(null, null, null, null, roles);

        await Assert.That(response.Id).IsNull();
        await Assert.That(response.Username).IsNull();
        await Assert.That(response.DisplayName).IsNull();
        await Assert.That(response.Email).IsNull();
        await Assert.That(response.Roles).IsSameReferenceAs(roles);
        await Assert.That(response.MustChangePassword).IsFalse();
    }
}
