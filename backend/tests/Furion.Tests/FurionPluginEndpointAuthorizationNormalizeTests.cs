// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;

namespace Furion.Tests;

/// <summary>
/// 插件端点授权归一的测试集合
/// </summary>
/// <remarks>
/// 无授权元数据时不加授权要求，由宿主后备策略决定是否匿名。
/// 裸授权特性补 FurionBearer 认证方案，声明权限时另补一条 Furion 策略。
/// 显式匿名一律优先，权限与授权要求都被忽略。
/// </remarks>
public sealed class FurionPluginEndpointAuthorizationNormalizeTests
{
    /// <summary>
    /// 插件标识
    /// </summary>
    private const string PluginId = "acme";

    /// <summary>
    /// 授权归一等价类
    /// </summary>
    public enum AuthorizationNormalizeCase
    {
        /// <summary>
        /// 没有任何授权元数据
        /// </summary>
        NoMetadata,

        /// <summary>
        /// 插件声明空的 <see cref="AuthorizeAttribute" />
        /// </summary>
        BareAuthorize,

        /// <summary>
        /// 插件声明指定认证方案的 <see cref="AuthorizeAttribute" />
        /// </summary>
        ExplicitSchemeAuthorize,

        /// <summary>
        /// 只声明权限
        /// </summary>
        Permission,

        /// <summary>
        /// 空 <see cref="AuthorizeAttribute" /> 与权限声明同时存在
        /// </summary>
        PermissionWithEmptyAuthorize,

        /// <summary>
        /// 只标 <see cref="AllowAnonymousAttribute" />
        /// </summary>
        AllowAnonymous,

        /// <summary>
        /// <see cref="AllowAnonymousAttribute" /> 与权限声明同时存在
        /// </summary>
        AllowAnonymousWithPermission
    }

    /// <summary>
    /// 验证各等价类的归一结果
    /// </summary>
    /// <param name="authorizationCase">等价类</param>
    [Test]
    [Arguments(AuthorizationNormalizeCase.NoMetadata)]
    [Arguments(AuthorizationNormalizeCase.BareAuthorize)]
    [Arguments(AuthorizationNormalizeCase.ExplicitSchemeAuthorize)]
    [Arguments(AuthorizationNormalizeCase.Permission)]
    [Arguments(AuthorizationNormalizeCase.PermissionWithEmptyAuthorize)]
    [Arguments(AuthorizationNormalizeCase.AllowAnonymous)]
    [Arguments(AuthorizationNormalizeCase.AllowAnonymousWithPermission)]
    public async Task Normalize_EquivalenceClass_ProducesExpectedAuthorization(AuthorizationNormalizeCase authorizationCase)
    {
        var metadata = CreateMetadata(authorizationCase);

        var (permission, anonymous) = FurionPluginEndpointAuthorization.Normalize(metadata, PluginId);

        var expectedPermission = authorizationCase is AuthorizationNormalizeCase.Permission or AuthorizationNormalizeCase.PermissionWithEmptyAuthorize
            ? "acme.probe.read"
            : null;
        var expectedAnonymous = authorizationCase is AuthorizationNormalizeCase.AllowAnonymous or AuthorizationNormalizeCase.AllowAnonymousWithPermission;
        await Assert.That(permission).IsEqualTo(expectedPermission);
        await Assert.That(anonymous).IsEqualTo(expectedAnonymous);

        switch (authorizationCase)
        {
            case AuthorizationNormalizeCase.NoMetadata:
                await Assert.That(metadata.OfType<IAuthorizeData>().Any()).IsFalse();
                break;
            case AuthorizationNormalizeCase.BareAuthorize:
                var bare = (AuthorizeAttribute)metadata[0];
                var bareData = (await Assert.That(metadata.OfType<IAuthorizeData>()).HasSingleItem())!;
                await Assert.That(bareData).IsSameReferenceAs(bare);
                await Assert.That(bare.AuthenticationSchemes).IsEqualTo(FurionDefaults.BearerAuthenticationScheme);
                await Assert.That(string.IsNullOrEmpty(bare.Policy)).IsTrue().Because("An empty Authorize written by a plugin must stay untouched.");
                break;
            case AuthorizationNormalizeCase.ExplicitSchemeAuthorize:
                var explicitScheme = (AuthorizeAttribute)metadata[0];
                var explicitData = (await Assert.That(metadata.OfType<IAuthorizeData>()).HasSingleItem())!;
                await Assert.That(explicitData).IsSameReferenceAs(explicitScheme);
                await Assert.That(explicitScheme.AuthenticationSchemes).IsEqualTo("HostCookies");
                await Assert.That(string.IsNullOrEmpty(explicitScheme.Policy)).IsTrue();
                break;
            case AuthorizationNormalizeCase.Permission:
                var permissionData = (await Assert.That(metadata.OfType<IAuthorizeData>()).HasSingleItem())!;
                await Assert.That(permissionData.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
                break;
            case AuthorizationNormalizeCase.PermissionWithEmptyAuthorize:
                var authorizeData = metadata.OfType<IAuthorizeData>().ToList();
                await Assert.That(authorizeData).Count().IsEqualTo(2);
                await Assert.That(authorizeData).Contains(static data => string.IsNullOrEmpty(data.Policy));
                await Assert.That(authorizeData).Contains(static data => data.Policy == FurionDefaults.FurionPolicyName);
                break;
            case AuthorizationNormalizeCase.AllowAnonymous:
            case AuthorizationNormalizeCase.AllowAnonymousWithPermission:
                await Assert.That(metadata.OfType<AuthorizeAttribute>().Any()).IsFalse();
                break;
        }
    }

    /// <summary>
    /// 按等价类构造端点元数据
    /// </summary>
    /// <param name="authorizationCase">等价类</param>
    /// <returns>端点元数据</returns>
    private static List<object> CreateMetadata(AuthorizationNormalizeCase authorizationCase) => authorizationCase switch
    {
        AuthorizationNormalizeCase.NoMetadata => [],
        AuthorizationNormalizeCase.BareAuthorize => [new AuthorizeAttribute()],
        AuthorizationNormalizeCase.ExplicitSchemeAuthorize => [new AuthorizeAttribute { AuthenticationSchemes = "HostCookies" }],
        AuthorizationNormalizeCase.Permission => [new FurionPermissionAttribute("probe.read")],
        AuthorizationNormalizeCase.PermissionWithEmptyAuthorize => [new AuthorizeAttribute(), new FurionPermissionAttribute("probe.read")],
        AuthorizationNormalizeCase.AllowAnonymous => [new AllowAnonymousAttribute()],
        AuthorizationNormalizeCase.AllowAnonymousWithPermission => [new AllowAnonymousAttribute(), new FurionPermissionAttribute("probe.read")],
        _ => throw new ArgumentOutOfRangeException(nameof(authorizationCase), authorizationCase, "Unsupported authorization normalize case.")
    };
}
