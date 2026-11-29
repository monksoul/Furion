// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 认证方式契约的测试
/// </summary>
/// <remarks>
/// 认证方式可以声明登录请求体类型，并直接以强类型凭据处理登录。
/// </remarks>
public sealed class FurionAuthenticationSchemeContractTests
{
    /// <summary>
    /// 验证认证方式契约提供带登录请求体类型的泛型版本
    /// </summary>
    [Test]
    public async Task GenericScheme_DeclaresTypedCredentials()
    {
        var generic = typeof(IFurionAuthenticationScheme).Assembly
            .GetType("Furion.Web.Authentication.IFurionAuthenticationScheme`1");

        await Assert.That(generic).IsNotNull()
            .Because("the authentication scheme contract must offer a generic form that declares the login request type");
        await Assert.That(typeof(IFurionAuthenticationScheme).IsAssignableFrom(generic)).IsTrue()
            .Because("the generic form must extend the non-generic device-discovery contract");

        var authentication = generic!.GetMethods()
            .Single(method => method.Name == "AuthenticateAsync" && method.GetParameters().Length == 3);
        await Assert.That(authentication.GetParameters()[1].ParameterType.IsGenericParameter).IsTrue()
            .Because("the generic scheme must accept the declared login request type instead of object");
    }

    /// <summary>
    /// 验证强类型凭据经非泛型契约流转
    /// </summary>
    [Test]
    public async Task GenericScheme_CarriesTypedCredentialsThroughNonGenericSurface()
    {
        var scheme = new TypedScheme();
        var nonGeneric = (IFurionAuthenticationScheme)scheme;
        var context = new FurionAuthenticationContext(new DefaultHttpContext(), "typed");

        await Assert.That(nonGeneric.LoginRequestType).IsEqualTo(typeof(LoginRequest));
        await Assert.That(await nonGeneric.AuthenticateAsync(context, new LoginRequest("alice"), CancellationToken.None)).IsNotNull();
        await Assert.That(await nonGeneric.AuthenticateAsync(context, "wrong-body-type", CancellationToken.None)).IsNull();
    }

    /// <summary>
    /// 登录请求体
    /// </summary>
    /// <param name="UserName">用户名</param>
    private sealed record LoginRequest(string UserName);

    /// <summary>
    /// 只接受强类型凭据的认证方式
    /// </summary>
    private sealed class TypedScheme : IFurionAuthenticationScheme<LoginRequest>
    {
        /// <summary>
        /// 是否支持跳转式认证
        /// </summary>
        public bool SupportsChallenge => false;
        /// <summary>
        /// 处理直接登录
        /// </summary>
        /// <param name="context">认证方式上下文</param>
        /// <param name="credentials">登录请求体</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>登录结果，凭据无效时为空</returns>
        public Task<FurionLoginResult?> AuthenticateAsync(FurionAuthenticationContext context, LoginRequest credentials, CancellationToken cancellationToken = default)
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, credentials.UserName)], "test");
            return Task.FromResult<FurionLoginResult?>(new FurionLoginResult(
                new ClaimsPrincipal(identity),
                new FurionTokenPair("access-token", "refresh-token", DateTimeOffset.UnixEpoch)));
        }
    }
}
