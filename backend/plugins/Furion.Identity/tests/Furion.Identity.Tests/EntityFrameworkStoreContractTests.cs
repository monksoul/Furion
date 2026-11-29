// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Furion.Identity.Tests;

/// <summary>
/// 默认存储实现的契约一致性测试
/// </summary>
/// <remarks>
/// 用户写入用原生 UserManager 封装的账号服务验证，角色读取仍按共享契约验证。
/// 数据库用内存 SQLite，用完即释放。
/// </remarks>
public sealed class EntityFrameworkStoreContractTests
{
    /// <summary>
    /// 创建已完成迁移的内存库上下文
    /// </summary>
    /// <param name="interceptor">可选的保存拦截器</param>
    /// <returns>数据库上下文</returns>
    private static FurionIdentityDbContext CreateContext(SaveChangesInterceptor? interceptor = null)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var builder = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection);
        if (interceptor is not null)
        {
            _ = builder.AddInterceptors(interceptor);
        }

        var context = new FurionIdentityDbContext(builder.Options);
        context.Database.Migrate();
        return context;
    }

    /// <summary>
    /// 用真实原生用户管理器组装账号服务
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <returns>账号服务</returns>
    private static FurionIdentityAccountService CreateAccountService(FurionIdentityDbContext db)
        => new(CreateUserManager(db), db, new NoopTokenRevoker());

    /// <summary>
    /// 用真实原生组件组装用户管理器
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <returns>用户管理器</returns>
    private static UserManager<FurionIdentityUser> CreateUserManager(FurionIdentityDbContext db)
        => new(
            new FurionIdentityUserStore(db),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<FurionIdentityUser>(),
            [new UserValidator<FurionIdentityUser>(new IdentityErrorDescriber())],
            [new PasswordValidator<FurionIdentityUser>(new IdentityErrorDescriber()), new FurionIdentityPasswordHardLimitValidator()],
            new FurionIdentityLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<FurionIdentityUser>>.Instance);

    /// <summary>
    /// 验证外部绑定命中、租户隔离与解绑
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExternalLoginStore_LinkFindUnlink(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var global = new FurionIdentityUser { Username = "global", DisplayName = "Global", TenantId = null };
        var tenant = new FurionIdentityUser { Username = "tenant", DisplayName = "Tenant", TenantId = "t1" };
        context.Users.AddRange(global, tenant);
        await context.SaveChangesAsync(cancellationToken);

        IFurionExternalLoginStore store = new EntityFrameworkExternalLoginStore(context);
        await store.LinkAsync(global.Id, "github", "42", null, cancellationToken);
        await store.LinkAsync(tenant.Id, "github", "42", "t1", cancellationToken);

        await Assert.That(await store.FindUserAsync("github", "42", null, cancellationToken)).IsEqualTo(global.Id);
        await Assert.That(await store.FindUserAsync("github", "42", "t1", cancellationToken)).IsEqualTo(tenant.Id);
        await Assert.That(await store.FindUserAsync("github", "99", null, cancellationToken)).IsNull();
        await store.UnlinkAsync(tenant.Id, "github", "t1", cancellationToken);
        await Assert.That(await store.FindUserAsync("github", "42", "t1", cancellationToken)).IsNull();
        await Assert.That(await store.FindUserAsync("github", "42", null, cancellationToken)).IsEqualTo(global.Id);
        await store.UnlinkAsync(global.Id, "github", null, cancellationToken);
        await Assert.That(await store.FindUserAsync("github", "42", null, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证宿主域管理面停用租户用户时，守卫按目标用户所属租户计数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AccountService_DisableFromHostDomain_GuardCountsInsideTargetTenant(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var accounts = CreateAccountService(context);
        _ = await accounts.CreateAsync("host-admin", "Host Admin", null, "Passw0rd!", string.Empty, cancellationToken);
        var tenantUser = await accounts.CreateAsync("t1-only", "T1 Only", null, "Passw0rd!", "t1", cancellationToken);

        var error = (await Assert.That(async () => await
            accounts.UpdateAsync(tenantUser, tenantId: null, "T1 Only", null, isEnabled: false, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.last_enabled_guard");
        await Assert.That(context.Users.AsNoTracking().Single(user => user.Username == "t1-only").IsEnabled).IsTrue().Because("the target tenant must keep its last enabled user.");
    }

    /// <summary>
    /// 验证租户段的用户管理面不能读写其他租户的用户
    /// </summary>
    /// <remarks>
    /// 另一个租户的用户对这个租户不可见，改资料、重设口令、删除都返回假且原行不变。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AccountService_CrossTenantUser_IsInvisible(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var accounts = CreateAccountService(context);
        var otherTenantUser = await accounts.CreateAsync("t2-user", "T2 User", null, "Passw0rd!", "t2", cancellationToken);

        await Assert.That(await accounts.UpdateAsync(otherTenantUser, "t1", "hijacked", null, true, cancellationToken)).IsFalse();
        await Assert.That(await accounts.ResetPasswordAsync(otherTenantUser, "t1", "Passw0rd!", cancellationToken)).IsFalse();
        await Assert.That(await accounts.DeleteAsync(otherTenantUser, "t1", cancellationToken)).IsFalse();
        var page = await new FurionIdentityUserReader(context).ListAsync("t1", 1, 20, cancellationToken);
        await Assert.That(page.Items).DoesNotContain(row => row.Id == otherTenantUser);

        var stored = context.Users.AsNoTracking().Single(user => user.Id == otherTenantUser);
        await Assert.That(stored.DisplayName).IsEqualTo("T2 User");
        await Assert.That(stored.PasswordHash).IsNotEqualTo("Passw0rd!");
        await Assert.That(context.Users.AsNoTracking().Any(user => user.Id == otherTenantUser)).IsTrue();
    }

    /// <summary>
    /// 验证租户段不能通过存储契约授予内置 admin
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_AssignAdminAtTenant_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var user = new FurionIdentityUser { Username = "role-user", DisplayName = "Role User", TenantId = "t1" };
        context.Users.Add(user);
        context.Roles.Add(new FurionIdentityRole { Name = "admin" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionRoleStore store = new EntityFrameworkRoleStore(context);

        var error = (await Assert.That(() => store.AssignRolesAsync(user.Id, "t1", ["admin"], cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("role.host_domain_required");
    }

    /// <summary>
    /// 验证按名称分配角色不区分大小写
    /// </summary>
    /// <remarks>
    /// 角色名解析统一走 Identity 的角色存储，与 RoleManager 的口径保持一致。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_AssignRoles_MatchesRoleNameCaseInsensitively(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var user = new FurionIdentityUser { Username = "case-user", DisplayName = "Case User", TenantId = "t1" };
        context.Users.Add(user);
        context.Roles.Add(new FurionIdentityRole { Name = "Ops" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionRoleStore store = new EntityFrameworkRoleStore(context);

        await store.AssignRolesAsync(user.Id, "t1", ["ops"], cancellationToken);
        var names = await store.GetRolesAsync(user.Id, "t1", cancellationToken);

        await Assert.That(names).Contains("Ops");
    }

    /// <summary>
    /// 验证角色存储不能按其他租户操作目标用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_CrossTenantUser_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var user = new FurionIdentityUser { Username = "other-tenant", DisplayName = "Other", TenantId = "t2" };
        context.Users.Add(user);
        context.Roles.Add(new FurionIdentityRole { Name = "viewer" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionRoleStore store = new EntityFrameworkRoleStore(context);

        var error = (await Assert.That(() => store.AssignRolesAsync(user.Id, "t1", ["viewer"], cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("tenant.forbidden");
        await Assert.That(async () => await store.GetRolesAsync(user.Id, "t1", cancellationToken)).ThrowsExactly<FurionIdentityException>();
    }

    /// <summary>
    /// 验证未知角色名被拒绝且不删除既有分配
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_UnknownRole_KeepsExistingAssignments(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var user = new FurionIdentityUser { Username = "role-user", DisplayName = "Role User", TenantId = "t1" };
        context.Users.Add(user);
        context.Roles.Add(new FurionIdentityRole { Name = "viewer" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionRoleStore store = new EntityFrameworkRoleStore(context);
        await store.AssignRolesAsync(user.Id, "t1", ["viewer"], cancellationToken);

        await Assert.That(() => store.AssignRolesAsync(user.Id, "t1", ["missing"], cancellationToken)).ThrowsExactly<FurionIdentityException>();

        await Assert.That(await store.GetRolesAsync(user.Id, "t1", cancellationToken)).Contains("viewer");
    }

    /// <summary>
    /// 验证角色授予与权限汇总按租户隔离
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_AssignAndCollect(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var user = new FurionIdentityUser { Username = "role-user", DisplayName = "Role User", TenantId = "t1" };
        context.Users.Add(user);
        context.Roles.Add(new FurionIdentityRole { Name = "viewer" });
        await context.SaveChangesAsync(cancellationToken);
        var roleId = context.Roles.Single().Id;
        context.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = roleId, Permission = "identity.users.view" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionRoleStore store = new EntityFrameworkRoleStore(context);
        await store.AssignRolesAsync(user.Id, "t1", ["viewer"], cancellationToken);

        await Assert.That(await store.GetRolesAsync(user.Id, "t1", cancellationToken)).Contains("viewer");
        await Assert.That(await store.GetPermissionsAsync(user.Id, "t1", cancellationToken)).Contains("identity.users.view");
    }

    /// <summary>
    /// 验证登录审计追加与按时间倒序读取
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthAuditStore_RecordAndReadBack(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        IFurionAuthAuditStore store = new EntityFrameworkAuthAuditStore(context);
        var baseTime = new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero);
        await store.RecordAsync(new FurionAuthAuditEntry(baseTime, "local", "alice", 1, "t1", FurionAuthAuditOutcome.Succeeded, "10.0.0.1"), cancellationToken);
        await store.RecordAsync(new FurionAuthAuditEntry(baseTime.AddMinutes(1), "local", "bob", null, "t1", FurionAuthAuditOutcome.Failed, null), cancellationToken);

        var recent = await store.GetRecentAsync(10, cancellationToken);

        await Assert.That(recent).Count().IsEqualTo(2);
        await Assert.That(recent[0].Username).IsEqualTo("bob");
        await Assert.That(recent[0].Outcome).IsEqualTo(FurionAuthAuditOutcome.Failed);
        await Assert.That(recent[0].UserId).IsNull();
        await Assert.That(recent[1].Username).IsEqualTo("alice");
        await Assert.That(recent[1].ClientAddress).IsEqualTo("10.0.0.1");
        await Assert.That(await store.GetRecentAsync(0, cancellationToken)).IsEmpty();
    }

    /// <summary>
    /// 验证租户成员关系判定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TenantMembershipStore_ListAndCheck(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        context.Users.Add(new FurionIdentityUser { Id = 5, Username = "u5", DisplayName = "u5", PasswordHash = "x", TenantId = "t1" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionTenantMembershipStore store = new EntityFrameworkTenantMembershipStore(context);

        await Assert.That(await store.GetTenantsAsync(5, cancellationToken)).Contains("t1");
        await Assert.That(await store.IsMemberAsync(5, "t1", cancellationToken)).IsTrue();
        await Assert.That(await store.IsMemberAsync(5, "t9", cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证同一用户在不同租户的角色互不串用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_TenantScopedAssignments_AreIsolated(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        context.Users.Add(new FurionIdentityUser { Id = 5, Username = "global-user", DisplayName = "Global", TenantId = null });
        context.Roles.AddRange(
            new FurionIdentityRole { Id = 1, Name = "global" },
            new FurionIdentityRole { Id = 2, Name = "tenant-a" },
            new FurionIdentityRole { Id = 3, Name = "tenant-b" });
        context.UserRoles.AddRange(
            new FurionIdentityUserRole { UserId = 5, RoleId = 1, TenantId = string.Empty },
            new FurionIdentityUserRole { UserId = 5, RoleId = 2, TenantId = "a" },
            new FurionIdentityUserRole { UserId = 5, RoleId = 3, TenantId = "b" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionRoleStore store = new EntityFrameworkRoleStore(context);

        await Assert.That(await store.GetRolesAsync(5, "a", cancellationToken)).IsEquivalentTo(["global", "tenant-a"], CollectionOrdering.Matching);
        await Assert.That(await store.GetRolesAsync(5, "b", cancellationToken)).IsEquivalentTo(["global", "tenant-b"], CollectionOrdering.Matching);
        await Assert.That(await store.GetRolesAsync(5, "c", cancellationToken)).IsEquivalentTo(["global"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证原生用户存储的角色读取与移除按租户隔离
    /// </summary>
    /// <remarks>
    /// 全局分配的空串角色对所有租户可见，其他租户的分配不可见也不可被本租户移除。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserStoreRoles_AreTenantScoped(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        context.Users.Add(new FurionIdentityUser { Id = 7, Username = "scoped-user", DisplayName = "Scoped", TenantId = "a" });
        context.Roles.AddRange(
            new FurionIdentityRole { Id = 1, Name = "global" },
            new FurionIdentityRole { Id = 2, Name = "tenant-a" },
            new FurionIdentityRole { Id = 3, Name = "tenant-b" });
        context.UserRoles.AddRange(
            new FurionIdentityUserRole { UserId = 7, RoleId = 1, TenantId = string.Empty },
            new FurionIdentityUserRole { UserId = 7, RoleId = 2, TenantId = "a" },
            new FurionIdentityUserRole { UserId = 7, RoleId = 2, TenantId = "b" },
            new FurionIdentityUserRole { UserId = 7, RoleId = 3, TenantId = "b" });
        await context.SaveChangesAsync(cancellationToken);
        var user = await context.Users.FindAsync([7], cancellationToken) ?? throw new InvalidOperationException("Seeded user was not found.");
        var store = new FurionIdentityUserStore(context);

        await Assert.That(await store.GetRolesAsync(user, cancellationToken)).IsEquivalentTo(["global", "tenant-a"], CollectionOrdering.Matching);
        await Assert.That(await store.IsInRoleAsync(user, "TENANT-A", cancellationToken)).IsTrue();
        await Assert.That(await store.IsInRoleAsync(user, "TENANT-B", cancellationToken)).IsFalse();

        await store.RemoveFromRoleAsync(user, "TENANT-A", cancellationToken);

        await Assert.That(await store.GetRolesAsync(user, cancellationToken)).IsEquivalentTo(["global"], CollectionOrdering.Matching);
        await Assert.That(await context.UserRoles.AnyAsync(link => link.UserId == 7 && link.RoleId == 2 && link.TenantId == "b", cancellationToken)).IsTrue();
        await Assert.That(await context.UserRoles.AnyAsync(link => link.UserId == 7 && link.RoleId == 3, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证同一角色同时全局分配与本租户分配时角色名只出现一次
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_SameRoleInGlobalAndTenant_ReturnsNameOnce(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        context.Users.Add(new FurionIdentityUser { Id = 6, Username = "dual-user", DisplayName = "Dual", TenantId = null });
        context.Roles.Add(new FurionIdentityRole { Id = 1, Name = "admin" });
        context.UserRoles.AddRange(
            new FurionIdentityUserRole { UserId = 6, RoleId = 1, TenantId = string.Empty },
            new FurionIdentityUserRole { UserId = 6, RoleId = 1, TenantId = "a" });
        await context.SaveChangesAsync(cancellationToken);
        IFurionRoleStore store = new EntityFrameworkRoleStore(context);

        await Assert.That(await store.GetRolesAsync(6, "a", cancellationToken)).IsEquivalentTo(["admin"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 管理员重置口令一次保存写入新散列
    /// </summary>
    /// <remarks>
    /// 分两次保存会在中间崩溃后留下空散列账号，重置必须一次写入。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AccountService_ResetPassword_WritesNewHashInSingleSave(CancellationToken cancellationToken)
    {
        var interceptor = new CountingSaveInterceptor();
        using var context = CreateContext(interceptor);
        var userManager = CreateUserManager(context);
        var account = new FurionIdentityAccountService(userManager, context, new NoopTokenRevoker());
        var user = new FurionIdentityUser
        {
            Username = "single-save",
            NormalizedUsername = "SINGLE-SAVE",
            DisplayName = "Single Save",
            Email = "single-save@example.com",
            IsEnabled = true
        };
        var created = await userManager.CreateAsync(user, "Passw0rd!");
        await Assert.That(created.Succeeded).IsTrue();
        interceptor.Reset();

        var reset = await account.ResetPasswordAsync(user.Id, null, "Another1!Password", cancellationToken);

        await Assert.That(reset).IsTrue();
        await Assert.That(interceptor.SaveCount).IsEqualTo(1).Because("a password reset must persist the new hash in one save");
        await Assert.That(user.PasswordHash).IsNotEmpty();
        var hasher = userManager.PasswordHasher;
        await Assert.That(hasher.VerifyHashedPassword(user, user.PasswordHash, "Another1!Password")).IsNotEqualTo(PasswordVerificationResult.Failed);
    }

    /// <summary>
    /// 管理员重置口令后清除账号锁定与失败计数
    /// </summary>
    /// <remarks>
    /// 被锁定的账号改密后必须能立即登录，否则支持流程失效。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AccountService_ResetPassword_ClearsLockoutAndFailedCount(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var userManager = CreateUserManager(context);
        var account = new FurionIdentityAccountService(userManager, context, new NoopTokenRevoker());
        var user = new FurionIdentityUser
        {
            Username = "locked",
            NormalizedUsername = "LOCKED",
            DisplayName = "Locked",
            Email = "locked@example.com",
            IsEnabled = true
        };
        var created = await userManager.CreateAsync(user, "Passw0rd!");
        await Assert.That(created.Succeeded).IsTrue();
        _ = await userManager.AccessFailedAsync(user);
        _ = await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10));
        await Assert.That(await userManager.IsLockedOutAsync(user)).IsTrue();

        var reset = await account.ResetPasswordAsync(user.Id, null, "Another1!Password", cancellationToken);

        await Assert.That(reset).IsTrue();
        await Assert.That(await userManager.GetLockoutEndDateAsync(user)).IsNull().Because("a password reset must clear the lockout end");
        await Assert.That(await userManager.GetAccessFailedCountAsync(user)).IsEqualTo(0).Because("a password reset must clear the access failed count");
        await Assert.That(await userManager.IsLockedOutAsync(user)).IsFalse();
    }

    /// <summary>
    /// 原生 GetUsersInRoleAsync 无法表达租户范围，直接拒绝
    /// </summary>
    /// <remarks>
    /// 原生签名不携带租户，返回全部租户的用户会跨租户泄漏。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserStore_GetUsersInRole_IsRejectedBecauseTenantIsNotExpressible(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var store = new FurionIdentityUserStore(context);

        var error = (await Assert.That(async () => await store.GetUsersInRoleAsync("ADMIN", cancellationToken)).ThrowsExactly<NotSupportedException>())!;

        await Assert.That(error.Message).Contains("IFurionUserDirectory");
    }
}

/// <summary>
/// 不执行吊销的令牌吊销器
/// </summary>
internal sealed class NoopTokenRevoker : IFurionTokenRevoker
{
    /// <inheritdoc />
    public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>
/// 统计保存次数的拦截器
/// </summary>
internal sealed class CountingSaveInterceptor : SaveChangesInterceptor
{
    /// <summary>
    /// 已发生的保存次数
    /// </summary>
    public int SaveCount { get; private set; }

    /// <summary>
    /// 重置保存次数
    /// </summary>
    public void Reset() => SaveCount = 0;

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        SaveCount++;
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}
