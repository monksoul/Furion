// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份管理接口的输入校验与并发保护的测试
/// </summary>
/// <remarks>
/// 权限标识必须在权限目录里登记，通配和未知标识都拒绝。
/// 用户角色数量超过上限时抛出带冻结错误码的异常。
/// 两个并发停用请求不会把启用用户数变成零。
/// </remarks>
[NotInParallel]
public sealed class FurionIdentityManagementTests
{
    /// <summary>
    /// 只含两条 acme 权限的权限目录
    /// </summary>
    /// <remarks>
    /// 目录内容与大脑扫描 acme 插件声明得到的结果一致。
    /// </remarks>
    private sealed class FakeCatalog : IFurionPermissionCatalog
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionPermissionDefinition> List() =>
        [
            new("acme.sample.view", "acme", "sample.view", "Sample View", null),
            new("acme.x.y", "acme", "x.y", "X Y", null)
        ];
    }

    /// <summary>
    /// 总是失败的令牌吊销器
    /// </summary>
    private sealed class ThrowingRevoker : IFurionTokenRevoker
    {
        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("token revoke failed");

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => throw new InvalidOperationException("token revoke failed");
    }

    /// <summary>
    /// 可赋值的请求上下文访问器
    /// </summary>
    /// <remarks>
    /// 测试按需给 <see cref="HttpContext" /> 赋值。
    /// </remarks>
    private sealed class MutableHttpContextAccessor : IHttpContextAccessor
    {
        /// <inheritdoc />
        public HttpContext? HttpContext { get; set; }
    }

    /// <summary>
    /// 宿主域租户，租户标识为空
    /// </summary>
    private sealed class HostDomainTenant : IFurionTenant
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
    /// 租户域租户，带租户标识
    /// </summary>
    private sealed class TenantDomainTenant : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => new("acme");

        /// <inheritdoc />
        public string? TenantId => "acme";

        /// <inheritdoc />
        public string? KeyPrefix => "acme";

        /// <inheritdoc />
        public string QualifyKey(string key) => "acme:" + key;

        /// <inheritdoc />
        public string QualifyPath(string path) => "/acme" + path;
    }

    /// <summary>
    /// 总是拒绝的用户名校验器
    /// </summary>
    private sealed class RejectingUserValidator : IUserValidator<FurionIdentityUser>
    {
        /// <inheritdoc />
        public Task<IdentityResult> ValidateAsync(UserManager<FurionIdentityUser> manager, FurionIdentityUser user) =>
            Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "TestRejected", Description = "The test user validator rejects every user." }));
    }

    /// <summary>
    /// 记录读取参数的审计存储桩
    /// </summary>
    private sealed class RecordingAuditStore : IFurionAuthAuditStore
    {
        /// <summary>
        /// 请求的最大行数
        /// </summary>
        public int RequestedTake { get; private set; }

        /// <summary>
        /// 请求的租户标识
        /// </summary>
        public string? RequestedTenant { get; private set; }

        /// <inheritdoc />
        public Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken)
        {
            RequestedTake = take;
            return Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, string? tenantId, CancellationToken cancellationToken = default)
        {
            RequestedTake = take;
            RequestedTenant = tenantId;
            return Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);
        }
    }

    /// <summary>
    /// 创建带指定权限的调用方上下文访问器
    /// </summary>
    /// <param name="permissions">调用方持有的权限码</param>
    /// <returns>HTTP 上下文访问器</returns>
    private static MutableHttpContextAccessor CreateCallerAccessor(params string[] permissions)
        => new()
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    permissions.Select(permission => new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, permission)),
                    "test"))
            }
        };

    /// <summary>
    /// 固定租户的测试租户上下文
    /// </summary>
    /// <param name="tenantId">租户标识</param>
    private sealed class FixedTenant(string tenantId) : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => null;

        /// <inheritdoc />
        public string? TenantId => tenantId;

        /// <inheritdoc />
        public string? KeyPrefix => tenantId + "@";

        /// <inheritdoc />
        public string QualifyKey(string key) => KeyPrefix + key;

        /// <inheritdoc />
        public string QualifyPath(string path) => tenantId + "/" + path;
    }

    /// <summary>
    /// 无租户的测试租户上下文
    /// </summary>
    private sealed class NullTenant : IFurionTenant
    {
        /// <summary>
        /// 共享实例
        /// </summary>
        public static NullTenant Instance { get; } = new();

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
    /// 验证租户域不能创建全局角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Create_FromTenant_RejectsGlobalRoleMutation(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(new TenantDomainTenant(), new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);

        var error = (await Assert.That(async () => await
            host.Roles.Create(new CreateRoleRequest("tenant-role", null), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.host_domain_required");
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await db.Roles.AnyAsync(cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证创建用户时按口令策略拒绝弱口令
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateUser_WeakPassword_RejectsWithPasswordPolicy(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);

        var error = (await Assert.That(async () => await
            host.Users.Create(new CreateUserRequest("weak", "Weak", null, "aaaaaaaa"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.password_policy");
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await db.Users.AnyAsync(cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证配置的口令最小长度按口令策略生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateAndResetPassword_ConfiguredMinimumBelowEight_FollowPasswordPolicy(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "*")],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(
            new HostDomainTenant(),
            accessor,
            new FakeCatalog(),
            configureAfter: static services => services.Configure<FurionIdentityOptions>(static options => options.PasswordRequiredLength = 5),
            cancellationToken: cancellationToken);

        var created = (await Assert.That(await
            host.Users.Create(new CreateUserRequest("short-password-user", "Short Password", null, "Aa1!b"), cancellationToken)).IsTypeOf<OkObjectResult>())!;
        var userId = (await Assert.That(created.Value).IsTypeOf<int>())!;

        var reset = await host.Users.ResetPassword(userId, new ResetPasswordRequest("Bb2!c"), cancellationToken);
        await Assert.That(reset).IsTypeOf<NoContentResult>();

        var error = (await Assert.That(async () => await
            host.Users.Create(new CreateUserRequest("too-short-password", "Too Short", null, "Aa1!"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(error.Code).IsEqualTo("user.password_policy");
    }

    /// <summary>
    /// 验证创建用户时套用用户校验器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateUser_UserValidatorFailure_Rejects(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            new HostDomainTenant(),
            new MutableHttpContextAccessor(),
            new FakeCatalog(),
            configureAfter: static services => services.AddScoped<IUserValidator<FurionIdentityUser>, RejectingUserValidator>(),
            cancellationToken: cancellationToken);

        var error = (await Assert.That(async () => await
            host.Users.Create(new CreateUserRequest("valid-name", "Valid", null, "Passw0rd!"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.validation_failed");
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await db.Users.AnyAsync(cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证大小写不同的用户名按同一账号拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateUser_CaseVariantUsername_Rejects(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);
        _ = await host.Users.Create(new CreateUserRequest("Alice", "Alice", null, "Passw0rd!"), cancellationToken);

        var error = (await Assert.That(async () => await
            host.Users.Create(new CreateUserRequest("alice", "Alice", null, "Passw0rd!"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.username_conflict");
    }

    /// <summary>
    /// 验证角色权限只接受权限目录登记的标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SetPermissions_RejectsWildcardAndUnknownPermission(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);
        int roleId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var role = new FurionIdentityRole { Name = "editor" };
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            roleId = role.Id;
        }

        foreach (var permission in new[] { "*", "acme.unknown", "no-dot" })
        {
            var error = (await Assert.That(async () => await
                host.Roles.SetPermissions(roleId, new SetRolePermissionsRequest([permission]), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
            await Assert.That(error.Code).IsEqualTo("role.permission_invalid");
        }

        var accepted = await host.Roles.SetPermissions(roleId, new SetRolePermissionsRequest(["acme.sample.view"]), cancellationToken);

        await Assert.That(accepted).IsTypeOf<NoContentResult>();
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        var stored = await db.RolePermissions.Where(link => link.RoleId == roleId).Select(link => link.Permission).ToArrayAsync(cancellationToken);
        await Assert.That(stored).IsEquivalentTo(["acme.sample.view"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证用户角色标识清单超上限时按冻结码拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssignRoles_TooManyRoles_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            NullTenant.Instance,
            CreateCallerAccessor(FurionDefaults.WildcardPermission),
            new FakeCatalog(),
            cancellationToken: cancellationToken);
        int userId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "u1", DisplayName = "U1", PasswordHash = "x" };
            seed.Users.Add(user);
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
        }

        var error = (await Assert.That(async () => await
            host.Users.AssignRoles(userId, new int[65], cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.roles_invalid");
    }

    /// <summary>
    /// 验证缺少调用方上下文时角色分配失败关闭
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssignRoles_WithoutCallerContext_Rejects(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(NullTenant.Instance, new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);
        int userId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "no-context", DisplayName = "No Context", PasswordHash = "x" };
            seed.Users.Add(user);
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
        }

        var error = (await Assert.That(async () => await
            host.Users.AssignRoles(userId, [], cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.assignment_escalation")
            .Because("a missing caller context must fail closed instead of skipping the escalation check.");
    }

    /// <summary>
    /// 验证缺少调用方上下文时重置口令失败关闭
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResetPassword_WithoutCallerContext_Rejects(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(NullTenant.Instance, new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);
        int userId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "reset-no-context", DisplayName = "Reset", PasswordHash = "x" };
            seed.Users.Add(user);
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
        }

        var error = (await Assert.That(async () => await
            host.Users.ResetPassword(userId, new ResetPasswordRequest("P@ssw0rd!"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.assignment_escalation")
            .Because("a missing caller context must fail closed instead of skipping the escalation check.");
    }

    /// <summary>
    /// 验证角色分配与口令重置都要求 <c>users.manage</c> 权限
    /// </summary>
    [Test]
    public async Task ManagementEndpoints_RequireUsersManagePermission()
    {
        var assignRoles = typeof(UsersController).GetMethod(nameof(UsersController.AssignRoles))!.GetCustomAttribute<FurionPermissionAttribute>();
        var resetPassword = typeof(UsersController).GetMethod(nameof(UsersController.ResetPassword))!.GetCustomAttribute<FurionPermissionAttribute>();

        await Assert.That(assignRoles).IsNotNull();
        await Assert.That(assignRoles!.Permission).IsEqualTo("users.manage");
        await Assert.That(resetPassword).IsNotNull();
        await Assert.That(resetPassword!.Permission).IsEqualTo("users.manage");
    }

    /// <summary>
    /// 验证两个并发停用请求不会把启用用户数归零
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Update_ConcurrentDisable_KeepsAtLeastOneEnabled(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            NullTenant.Instance,
            CreateCallerAccessor(FurionDefaults.WildcardPermission),
            new FakeCatalog(),
            cancellationToken: cancellationToken);
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            seed.Users.Add(new FurionIdentityUser { Username = "a", DisplayName = "A", PasswordHash = "x" });
            seed.Users.Add(new FurionIdentityUser { Username = "b", DisplayName = "B", PasswordHash = "x" });
            await seed.SaveChangesAsync(cancellationToken);
        }

        var disableB = GuardAsync(host.Users.Update(2, new UpdateUserRequest("B", "b@x.io", false), cancellationToken));
        var disableA = GuardAsync(host.Users.Update(1, new UpdateUserRequest("A", "a@x.io", false), cancellationToken));
        var results = await Task.WhenAll(disableB, disableA);

        await Assert.That(results.Count(code => code is "user.last_enabled_guard")).IsEqualTo(1);

        await using var verify = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await verify.Users.CountAsync(user => user.IsEnabled, cancellationToken)).IsEqualTo(1);
    }

    /// <summary>
    /// 执行停用请求并返回被守卫拒绝时的冻结码
    /// </summary>
    /// <param name="request">停用请求任务</param>
    /// <returns>被拒绝时的错误码，成功时为空</returns>
    private static async Task<string?> GuardAsync(Task<IActionResult> request)
    {
        try
        {
            await request;
            return null;
        }
        catch (FurionIdentityException error)
        {
            return error.Code;
        }
    }

    /// <summary>
    /// 验证同一用户在不同租户可持有同一角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssignRoles_DifferentTenants_KeepSeparateLinks(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            new FixedTenant("t1"),
            CreateCallerAccessor(FurionDefaults.WildcardPermission),
            new FakeCatalog(),
            cancellationToken: cancellationToken);
        int userId;
        int roleId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "tenant-user", DisplayName = "Tenant User", PasswordHash = "x" };
            var role = new FurionIdentityRole { Name = "tenant-role" };
            seed.Users.Add(user);
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
            roleId = role.Id;
        }

        await host.Users.AssignRoles(userId, [roleId], cancellationToken);
        await using var second = await IdentityManagementHost.CreateAsync(
            new FixedTenant("t2"),
            CreateCallerAccessor(FurionDefaults.WildcardPermission),
            new FakeCatalog(),
            dataPath: host.DataPath,
            cancellationToken: cancellationToken);
        await second.Users.AssignRoles(userId, [roleId], cancellationToken);

        await using var db = await host.CreateDbContextAsync(cancellationToken);
        var links = await db.UserRoles.AsNoTracking().Where(link => link.UserId == userId).ToListAsync(cancellationToken);
        await Assert.That(links.Select(link => link.TenantId).Order(StringComparer.Ordinal).ToList()).IsEquivalentTo(["t1", "t2"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证租户调用者不能分配超出自身权限的角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssignRoles_PermissionEscalation_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "users.manage")],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(new FixedTenant("t1"), accessor, new FakeCatalog(), cancellationToken: cancellationToken);
        int userId;
        int roleId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "tenant-user", DisplayName = "Tenant User", TenantId = "t1", PasswordHash = "x" };
            var role = new FurionIdentityRole { Name = "settings-role" };
            seed.Users.Add(user);
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            seed.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = role.Id, Permission = "settings.manage" });
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
            roleId = role.Id;
        }

        var error = (await Assert.That(async () => await host.Users.AssignRoles(userId, [roleId], cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.assignment_escalation");
    }

    /// <summary>
    /// 验证目标用户权限更高时不能改写其角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssignRoles_TargetHoldsHigherPrivilege_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "users.manage")],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(new FixedTenant("t1"), accessor, new FakeCatalog(), cancellationToken: cancellationToken);
        int targetId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var target = new FurionIdentityUser { Username = "tenant-admin", DisplayName = "Tenant Admin", TenantId = "t1", PasswordHash = "x" };
            var adminRole = new FurionIdentityRole { Name = "tenant-admin-role" };
            seed.Users.Add(target);
            seed.Roles.Add(adminRole);
            await seed.SaveChangesAsync(cancellationToken);
            seed.UserRoles.Add(new FurionIdentityUserRole { UserId = target.Id, RoleId = adminRole.Id, TenantId = "t1" });
            seed.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = adminRole.Id, Permission = "identity.users.manage" });
            await seed.SaveChangesAsync(cancellationToken);
            targetId = target.Id;
        }

        var error = (await Assert.That(async () => await host.Users.AssignRoles(targetId, [], cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.assignment_escalation");
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await db.UserRoles.AnyAsync(link => link.UserId == targetId, cancellationToken)).IsTrue().Because("the higher-privileged target must keep its roles.");
    }

    /// <summary>
    /// 验证删除角色后令牌吊销失败会回滚删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Delete_WhenTokenRevocationFails_KeepsRole(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            new HostDomainTenant(),
            new MutableHttpContextAccessor(),
            new FakeCatalog(),
            configure: static services => services.AddSingleton<IFurionTokenRevoker, ThrowingRevoker>(),
            cancellationToken: cancellationToken);
        int roleId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "role-member", DisplayName = "Role Member", PasswordHash = "x" };
            var role = new FurionIdentityRole { Name = "rollback-role" };
            seed.Users.Add(user);
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            seed.UserRoles.Add(new FurionIdentityUserRole { UserId = user.Id, RoleId = role.Id, TenantId = string.Empty });
            await seed.SaveChangesAsync(cancellationToken);
            roleId = role.Id;
        }

        _ = (await Assert.That(() => host.Roles.Delete(roleId, cancellationToken)).ThrowsExactly<InvalidOperationException>())!;

        await using var db = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await db.Roles.AsNoTracking().AnyAsync(candidate => candidate.Id == roleId, cancellationToken)).IsTrue()
            .Because("a failed token revocation must roll back the role deletion.");
    }

    /// <summary>
    /// 验证删除最后一个启用用户被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Delete_LastEnabledUser_IsRejected(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, "7"),
                        new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "identity.users.manage")
                    ],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), accessor, new FakeCatalog(), cancellationToken: cancellationToken);
        int userId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "only-enabled", DisplayName = "Only Enabled", IsEnabled = true, PasswordHash = "x" };
            seed.Users.Add(user);
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
        }

        var error = (await Assert.That(() => host.Users.Delete(userId, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.last_enabled_guard");
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await db.Users.AsNoTracking().AnyAsync(candidate => candidate.Id == userId, cancellationToken)).IsTrue()
            .Because("the last enabled user must not be deleted.");
    }

    /// <summary>
    /// 验证移除最后一个管理员角色被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssignRoles_RemovingLastAdministrator_IsRejected(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);
        int userId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var user = new FurionIdentityUser { Username = "last-admin", DisplayName = "Last Admin", IsEnabled = true, PasswordHash = "x" };
            var administrator = new FurionIdentityRole { Name = FurionIdentityBootstrapper.BuiltInAdminRoleName };
            seed.Users.Add(user);
            seed.Roles.Add(administrator);
            await seed.SaveChangesAsync(cancellationToken);
            seed.UserRoles.Add(new FurionIdentityUserRole { UserId = user.Id, RoleId = administrator.Id, TenantId = string.Empty });
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
        }

        var directory = host.Services.GetRequiredService<IFurionUserDirectoryAdministration>();
        var error = (await Assert.That(() => directory.AssignUserRolesAsync(userId, null, [], cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.last_admin_guard");
    }

    /// <summary>
    /// 验证不能删除权限高于调用者的角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Delete_RoleWithHigherPermission_IsRejected(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "identity.users.manage")],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), accessor, new FakeCatalog(), cancellationToken: cancellationToken);
        int roleId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var role = new FurionIdentityRole { Name = "settings-role" };
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            seed.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = role.Id, Permission = "settings.manage" });
            await seed.SaveChangesAsync(cancellationToken);
            roleId = role.Id;
        }

        var error = (await Assert.That(() => host.Roles.Delete(roleId, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.assignment_escalation");
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        await Assert.That(await db.Roles.AsNoTracking().AnyAsync(candidate => candidate.Id == roleId, cancellationToken)).IsTrue()
            .Because("a role with permissions above the caller must not be deleted.");
    }

    /// <summary>
    /// 验证角色管理员不能授予自己没有的权限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SetPermissions_CallerCannotGrantUnownedPermission(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "identity.roles.manage")],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), accessor, new FakeCatalog(), cancellationToken: cancellationToken);
        int roleId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var role = new FurionIdentityRole { Name = "settings-role" };
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            roleId = role.Id;
        }

        var error = (await Assert.That(async () => await host.Roles.SetPermissions(roleId, new SetRolePermissionsRequest(["acme.sample.view"]), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.assignment_escalation");
    }

    /// <summary>
    /// 验证持有父级权限的调用者可授予子权限
    /// </summary>
    /// <remarks>
    /// 持有 <c>acme.x.manage</c> 可授予 <c>acme.x.y</c>。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SetPermissions_CallerWithParentManage_CanGrantChildPermission(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "acme.x.manage")],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(new HostDomainTenant(), accessor, new FakeCatalog(), cancellationToken: cancellationToken);
        int roleId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var role = new FurionIdentityRole { Name = "child-editor" };
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            roleId = role.Id;
        }

        var result = await host.Roles.SetPermissions(roleId, new SetRolePermissionsRequest(["acme.x.y"]), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await using var db = await host.CreateDbContextAsync(cancellationToken);
        var stored = await db.RolePermissions.Where(link => link.RoleId == roleId).Select(link => link.Permission).ToArrayAsync(cancellationToken);
        await Assert.That(stored).IsEquivalentTo(["acme.x.y"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证用户管理员不能重置权限更高账号的口令
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResetPassword_TargetHasHigherPermission_Rejected(CancellationToken cancellationToken)
    {
        var accessor = new MutableHttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, "identity.users.manage")],
                    "test"))
            }
        };
        await using var host = await IdentityManagementHost.CreateAsync(new FixedTenant("t1"), accessor, new FakeCatalog(), cancellationToken: cancellationToken);
        int targetId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var target = new FurionIdentityUser { Username = "settings-admin", DisplayName = "Settings Admin", TenantId = "t1", PasswordHash = "x" };
            var role = new FurionIdentityRole { Name = "settings-role" };
            seed.Users.Add(target);
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            seed.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = role.Id, Permission = "settings.manage" });
            seed.UserRoles.Add(new FurionIdentityUserRole { UserId = target.Id, RoleId = role.Id, TenantId = "t1" });
            await seed.SaveChangesAsync(cancellationToken);
            targetId = target.Id;
        }

        var error = (await Assert.That(async () => await host.Users.ResetPassword(targetId, new ResetPasswordRequest("NewPassword1!"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.assignment_escalation");
    }

    /// <summary>
    /// 验证租户管理员只看到本租户用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task List_TenantScope_OnlyOwnUsers(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(new FixedTenant("t1"), new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            seed.Users.AddRange(
                new FurionIdentityUser { Username = "global-user", DisplayName = "Global", PasswordHash = "x" },
                new FurionIdentityUser { Username = "t1-user", DisplayName = "T1", PasswordHash = "x", TenantId = "t1" },
                new FurionIdentityUser { Username = "t2-user", DisplayName = "T2", PasswordHash = "x", TenantId = "t2" });
            await seed.SaveChangesAsync(cancellationToken);
        }

        var result = await host.Users.List(1, 20, cancellationToken);

        var page = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionIdentityPage<FurionUserDirectoryRow>>())!;
        var row = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(row.Username).IsEqualTo("t1-user");
    }

    /// <summary>
    /// 验证租户创建的用户写入当前租户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Create_TenantScope_AssignsCurrentTenant(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(new FixedTenant("t1"), new MutableHttpContextAccessor(), new FakeCatalog(), cancellationToken: cancellationToken);

        _ = await host.Users.Create(new CreateUserRequest("created-in-t1", "T1", null, "P@ssw0rd!"), cancellationToken);

        await using var db = await host.CreateDbContextAsync(cancellationToken);
        var user = await db.Users.AsNoTracking().SingleAsync(candidate => candidate.Username == "created-in-t1", cancellationToken);
        await Assert.That(user.TenantId).IsEqualTo("t1");
    }

    /// <summary>
    /// 验证租户管理员访问其他租户用户返回未找到
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Mutations_TenantScope_RejectOtherTenantUser(CancellationToken cancellationToken)
    {
        await using var host = await IdentityManagementHost.CreateAsync(
            new FixedTenant("t1"),
            CreateCallerAccessor(FurionDefaults.WildcardPermission),
            new FakeCatalog(),
            cancellationToken: cancellationToken);
        int otherId;
        await using (var seed = await host.CreateDbContextAsync(cancellationToken))
        {
            var other = new FurionIdentityUser { Username = "other-tenant", DisplayName = "Other", PasswordHash = "x", TenantId = "t2" };
            seed.Users.Add(other);
            await seed.SaveChangesAsync(cancellationToken);
            otherId = other.Id;
        }

        await Assert.That(await host.Users.Get(otherId, cancellationToken)).IsTypeOf<NotFoundResult>();
        await Assert.That(await host.Users.Update(otherId, new UpdateUserRequest("Changed", null, false), cancellationToken)).IsTypeOf<NotFoundResult>();
        await Assert.That(await host.Users.Delete(otherId, cancellationToken)).IsTypeOf<NotFoundResult>();
        await Assert.That(await host.Users.ResetPassword(otherId, new ResetPasswordRequest("P@ssw0rd!"), cancellationToken)).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 验证登录审计只返回当前租户的记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Audits_TenantScope_OnlyOwnEntries(CancellationToken cancellationToken)
    {
        var store = new InMemoryAuthAuditStore();
        var now = DateTimeOffset.UtcNow;
        await store.RecordAsync(new FurionAuthAuditEntry(now, "p", "t1-user", 1, "t1", FurionAuthAuditOutcome.Succeeded, null), cancellationToken);
        await store.RecordAsync(new FurionAuthAuditEntry(now.AddSeconds(1), "p", "t2-user", 2, "t2", FurionAuthAuditOutcome.Succeeded, null), cancellationToken);
        var controller = new AuditsController(store, new FixedTenant("t1"));

        var result = await controller.List(50, cancellationToken);

        var rows = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsAssignableTo<IReadOnlyList<FurionAuthAuditEntry>>())!;
        var entry = (await Assert.That(rows).HasSingleItem())!;
        await Assert.That(entry.Username).IsEqualTo("t1-user");
    }

    /// <summary>
    /// 验证无租户时把最大行数下推到审计存储
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Audits_WithoutTenant_PushesTakeDownToStore(CancellationToken cancellationToken)
    {
        var store = new RecordingAuditStore();
        var controller = new AuditsController(store, new FixedTenant(string.Empty));

        _ = await controller.List(7, cancellationToken);

        await Assert.That(store.RequestedTake).IsEqualTo(7);
        await Assert.That(store.RequestedTenant).IsNull();
    }
}
