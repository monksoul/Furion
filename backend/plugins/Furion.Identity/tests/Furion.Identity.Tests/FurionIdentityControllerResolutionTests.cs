// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Tests.Support;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份控制器从插件容器解析的测试
/// </summary>
/// <remarks>
/// 控制器构造参数必须全部由插件容器提供，不能由测试手工创建。
/// </remarks>
public sealed class FurionIdentityControllerResolutionTests
{
    /// <summary>
    /// 验证用户控制器可从插件容器解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UsersController_ResolvesFromPluginServiceProvider(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            new NullTenant(),
            new HttpContextAccessor(),
            new EmptyCatalog(),
            cancellationToken: cancellationToken);

        await Assert.That(host.Users).IsNotNull();
        await Assert.That(host.Roles).IsNotNull();
    }

    /// <summary>
    /// 验证控制器权限短码与冻结值一致
    /// </summary>
    [Test]
    public async Task Permissions_UseConstants()
    {
        var expected = new HashSet<string>(StringComparer.Ordinal)
        {
            "audits.view",
            "roles.view",
            "roles.manage",
            "users.view",
            "users.manage"
        };
        var actual = new HashSet<string>(StringComparer.Ordinal);
        foreach (var controller in new[] { typeof(AuditsController), typeof(RolesController), typeof(UsersController) })
        {
            foreach (var attribute in controller.GetCustomAttributes<FurionPermissionAttribute>(inherit: true)
                         .Concat(controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                             .SelectMany(static method => method.GetCustomAttributes<FurionPermissionAttribute>(inherit: true))))
            {
                actual.Add(attribute.Permission);
            }
        }

        await Assert.That(actual.SetEquals(expected)).IsTrue();
    }

    /// <summary>
    /// 验证自助改密绑定 Furion 授权策略
    /// </summary>
    [Test]
    public async Task ProfileController_BindsFurionPolicy()
    {
        var attribute = typeof(ProfileController).GetCustomAttribute<AuthorizeAttribute>();

        await Assert.That(attribute).IsNotNull();
        await Assert.That(attribute.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
    }

    /// <summary>
    /// 无租户上下文
    /// </summary>
    private sealed class NullTenant : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => null;

        /// <inheritdoc />
        public string? TenantId => null;

        /// <inheritdoc />
        public string? KeyPrefix => null;

        /// <inheritdoc />
        public string QualifyKey(string key) => key;

        /// <inheritdoc />
        public string QualifyPath(string path) => path;
    }

    /// <summary>
    /// 空权限目录
    /// </summary>
    private sealed class EmptyCatalog : IFurionPermissionCatalog
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionPermissionDefinition> List() => [];
    }
}
