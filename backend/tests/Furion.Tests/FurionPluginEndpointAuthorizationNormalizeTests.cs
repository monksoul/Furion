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
/// 裸授权特性补 <c>FurionBearer</c> 认证方案并归一为 <c>Furion</c> 策略。
/// 声明权限且缺 <c>Furion</c> 策略时补一条，显式匿名优先并忽略权限与授权要求。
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
    /// 验证各等价类的权限、匿名与元数据归一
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
                await Assert.That(metadata.OfType<IAuthorizeData>()).IsEmpty();
                break;
            case AuthorizationNormalizeCase.BareAuthorize:
                var bare = (AuthorizeAttribute)metadata[0];
                var bareData = (await Assert.That(metadata.OfType<IAuthorizeData>()).HasSingleItem())!;
                await Assert.That(bareData).IsSameReferenceAs(bare);
                await Assert.That(bare.AuthenticationSchemes).IsEqualTo(FurionDefaults.BearerAuthenticationScheme);
                await Assert.That(bare.Policy).IsEqualTo(FurionDefaults.FurionPolicyName)
                    .Because("A bare Authorize on a plugin endpoint must bind the Furion policy so the gate and tenant consistency checks run.");
                break;
            case AuthorizationNormalizeCase.ExplicitSchemeAuthorize:
                var explicitScheme = (AuthorizeAttribute)metadata[0];
                var explicitData = (await Assert.That(metadata.OfType<IAuthorizeData>()).HasSingleItem())!;
                await Assert.That(explicitData).IsSameReferenceAs(explicitScheme);
                await Assert.That(explicitScheme.AuthenticationSchemes).IsEqualTo("HostCookies");
                await Assert.That(string.IsNullOrEmpty(explicitScheme.Policy)).IsTrue();
                break;
            case AuthorizationNormalizeCase.Permission:
                var permissionData = (await Assert.That(metadata.OfType<AuthorizeAttribute>()).HasSingleItem())!;
                await Assert.That(permissionData.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
                break;
            case AuthorizationNormalizeCase.PermissionWithEmptyAuthorize:
                var authorizeData = metadata.OfType<AuthorizeAttribute>().ToArray();
                await Assert.That(authorizeData.Length).IsEqualTo(2);
                foreach (var item in authorizeData)
                {
                    await Assert.That(item.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
                }

                await Assert.That(metadata.OfType<FurionPermissionAttribute>().Single().Permission).IsEqualTo("probe.read");
                break;
            case AuthorizationNormalizeCase.AllowAnonymous:
                await Assert.That(metadata.OfType<AuthorizeAttribute>()).IsEmpty();
                break;
            case AuthorizationNormalizeCase.AllowAnonymousWithPermission:
                var declared = (await Assert.That(metadata.OfType<AuthorizeAttribute>()).HasSingleItem())!;
                await Assert.That(declared.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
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
