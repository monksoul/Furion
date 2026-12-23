// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Models;
using Furion.Identity.Tests.Support;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 管理写操作审计的测试
/// </summary>
/// <remarks>
/// 管理控制器写操作记录操作者、动作与目标。
/// </remarks>
public sealed class FurionIdentityAdministrationAuditTests
{
    /// <summary>
    /// 验证用户与角色管理写操作记录操作者、动作与目标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AdminMutations_RecordActorAndAction(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            new HostTenant(),
            CreateAccessor(),
            new EmptyCatalog(),
            cancellationToken: cancellationToken);

        var created = (await Assert.That(await host.Users.Create(new CreateUserRequest("audited-user", "Audited User", null, "Passw0rd!2026"), cancellationToken)).IsTypeOf<OkObjectResult>())!;
        var userId = (int)created.Value!;
        var roleCreated = (await Assert.That(await host.Roles.Create(new CreateRoleRequest("audited-role", null), cancellationToken)).IsTypeOf<OkObjectResult>())!;
        var roleId = (int)roleCreated.Value!;

        await using var db = await host.CreateDbContextAsync(cancellationToken);
        var auditStore = host.Services.GetRequiredService<IFurionAuthAuditStore>();
        var entries = await auditStore.GetRecentAsync(10, cancellationToken);
        var userEntry = entries.First(entry => entry.Action == "user.create");
        await Assert.That(userEntry.ActorUserId).IsEqualTo(7);
        await Assert.That(userEntry.Username).IsEqualTo("alice");
        await Assert.That(userEntry.TargetType).IsEqualTo("user");
        await Assert.That(userEntry.TargetId).IsEqualTo(userId.ToString(CultureInfo.InvariantCulture));
        var roleEntry = entries.First(entry => entry.Action == "role.create");
        await Assert.That(roleEntry.ActorUserId).IsEqualTo(7);
        await Assert.That(roleEntry.TargetType).IsEqualTo("role");
        await Assert.That(roleEntry.TargetId).IsEqualTo(roleId.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 创建带操作者声明的请求上下文访问器
    /// </summary>
    /// <returns>HTTP 上下文访问器</returns>
    private static IHttpContextAccessor CreateAccessor()
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Name, "alice")],
                "test"))
        };
        return new HttpContextAccessor { HttpContext = context };
    }

    /// <summary>
    /// 宿主域租户
    /// </summary>
    private sealed class HostTenant : IFurionTenant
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
