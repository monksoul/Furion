// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using System.Runtime.CompilerServices;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 认证响应契约形状测试
/// </summary>
/// <remarks>
/// 令牌对、登录结果、登录响应体、当前用户响应与认证方式响应是对外契约。
/// 成员集合与不可变约束不允许变化。
/// 令牌对与登录结果一经构造即合法，其余响应体在构造时校验入参。
/// </remarks>
public sealed class FurionAuthenticationContractShapeTests
{
    /// <summary>
    /// 验证令牌对拒绝空令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TokenPair_RejectsEmpty(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(() => new FurionTokenPair(" ", "refresh", DateTimeOffset.UtcNow)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionTokenPair("access", "", DateTimeOffset.UtcNow)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证登录结果在构造时校验主体与令牌对
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoginResponse_RejectsInvalidArguments(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var tokens = new FurionTokenPair("access", "refresh", DateTimeOffset.UtcNow);
        var unauthenticated = new ClaimsPrincipal(new ClaimsIdentity());
        await Assert.That(() => new FurionLoginResult(null!, tokens)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => new FurionLoginResult(unauthenticated, null!)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => new FurionLoginResult(unauthenticated, tokens)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证登录响应体在构造时校验令牌与身份字段
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoginResponseBody_RejectsInvalidArguments(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var tokens = new FurionTokenPair("access", "refresh", DateTimeOffset.UtcNow);
        await Assert.That(() => new FurionLoginResponse(null!, "user", "User", [])).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => new FurionLoginResponse(tokens, " ", "User", [])).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionLoginResponse(tokens, "user", "", [])).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionLoginResponse(tokens, "user", "User", null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证认证方式响应拒绝空标识与空显示名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_RejectsBlankIdentity(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(() => new FurionAuthenticationProvider(" ", "Provider", false)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionAuthenticationProvider("plugin", "", false)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证五个响应类型的公开成员集合固定且不可变
    /// </summary>
    /// <remarks>
    /// 令牌对、登录结果与登录响应体的属性全部只读，with 表达式改不动。
    /// <see cref="FurionCurrentUserResponse"/> 的属性为 init-only，只能经校验构造后对象初始化器赋值一次。
    /// 认证方式响应为构造后只读，属性不可再被赋值。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResponseShapes_KeepMinimalImmutableMembers(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(PublicPropertyNames(typeof(FurionTokenPair))).IsEquivalentTo(
        [
            "AccessToken", "RefreshToken", "AccessTokenExpiresAtUtc", "RefreshTokenExpiresAtUtc"
        ]);
        await Assert.That(PublicPropertyNames(typeof(FurionLoginResult))).IsEquivalentTo(
        [
            "Principal", "Tokens"
        ]);
        await Assert.That(PublicPropertyNames(typeof(FurionLoginResponse))).IsEquivalentTo(
        [
            "Tokens", "Username", "DisplayName", "Roles"
        ]);
        await Assert.That(PublicPropertyNames(typeof(FurionCurrentUserResponse))).IsEquivalentTo(
        [
            "Id", "Username", "DisplayName", "Email", "Roles", "MustChangePassword"
        ]);
        await Assert.That(PublicPropertyNames(typeof(FurionAuthenticationProvider))).IsEquivalentTo(
        [
            "PluginId", "DisplayName", "SupportsChallenge", "SupportsSetup"
        ]);

        foreach (var type in new[] { typeof(FurionTokenPair), typeof(FurionLoginResult), typeof(FurionLoginResponse), typeof(FurionCurrentUserResponse), typeof(FurionAuthenticationProvider) })
        {
            await Assert.That(type.IsSealed).IsTrue().Because($"{type.Name} is part of the public authentication contract and must stay sealed.");
        }

        foreach (var type in new[] { typeof(FurionTokenPair), typeof(FurionLoginResult), typeof(FurionLoginResponse) })
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                await Assert.That(property.GetSetMethod(nonPublic: true)).IsNull().Because($"{type.Name}.{property.Name} must be get-only so it can never be rebuilt into an invalid value.");
            }
        }

        foreach (var property in typeof(FurionCurrentUserResponse).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var setter = property.GetSetMethod(nonPublic: false);
            var initOnly = setter is not null
                && setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));
            await Assert.That(initOnly).IsTrue().Because($"{nameof(FurionCurrentUserResponse)}.{property.Name} must be init-only, not publicly settable.");
        }

        foreach (var property in typeof(FurionAuthenticationProvider).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            await Assert.That(property.GetSetMethod(nonPublic: true)).IsNull()
                .Because($"{nameof(FurionAuthenticationProvider)}.{property.Name} must stay get-only so a constructed provider can never be rebuilt into an invalid value.");
        }
    }

    /// <summary>
    /// 取类型公开实例属性名
    /// </summary>
    /// <param name="type">目标类型</param>
    /// <returns>属性名清单</returns>
    private static string[] PublicPropertyNames(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name)];
}
