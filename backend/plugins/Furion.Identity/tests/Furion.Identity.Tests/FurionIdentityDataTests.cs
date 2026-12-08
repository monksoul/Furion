// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Furion.Tenancy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份数据存储与用户目录的测试
/// </summary>
public sealed class FurionIdentityDataTests
{
    /// <summary>
    /// 验证重复用户名时抛 <see cref="DbUpdateException" />
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveChanges_DuplicateUsername_ThrowsDbUpdateException(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        db.Users.Add(new FurionIdentityUser { Username = "furion", PasswordHash = "x" });
        await db.SaveChangesAsync(cancellationToken);

        db.Users.Add(new FurionIdentityUser { Username = "furion", PasswordHash = "y" });

        await Assert.That(() => db.SaveChangesAsync(cancellationToken)).Throws<DbUpdateException>();
    }

    /// <summary>
    /// 验证创建时间来自注入的时钟而不是系统时钟
    /// </summary>
    /// <remarks>
    /// 同一批保存的用户与角色共用同一时刻。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveChanges_StampsCreatedAtFromTimeProvider(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        var instant = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var clock = new FakeTimeProvider(instant);
        await using var db = new FurionIdentityDbContext(database.Options, clock);
        var user = new FurionIdentityUser { Username = "clock-user", PasswordHash = "x" };
        var role = new FurionIdentityRole { Name = "clock-role" };
        db.Users.Add(user);
        db.Roles.Add(role);

        await db.SaveChangesAsync(cancellationToken);

        await Assert.That(user.CreatedAt).IsEqualTo(instant.UtcDateTime);
        await Assert.That(role.CreatedAt).IsEqualTo(instant.UtcDateTime);
    }

    /// <summary>
    /// 验证重复角色名时抛 <see cref="DbUpdateException" />
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveChanges_DuplicateRoleName_ThrowsDbUpdateException(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        db.Roles.Add(new FurionIdentityRole { Name = "admin" });
        await db.SaveChangesAsync(cancellationToken);

        db.Roles.Add(new FurionIdentityRole { Name = "admin" });

        await Assert.That(() => db.SaveChangesAsync(cancellationToken)).Throws<DbUpdateException>();
    }

    /// <summary>
    /// 验证分配角色时经作用域写吊销审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserDirectory_AssignRoles_RecordsRevocationThroughRegisteredAuditStore(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        int userId;
        int roleId;
        await using (var seed = new FurionIdentityDbContext(database.Options))
        {
            var user = new FurionIdentityUser { Username = "furion", IsEnabled = true };
            var role = new FurionIdentityRole { Name = "viewer" };
            seed.Users.Add(user);
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            userId = user.Id;
            roleId = role.Id;
        }

        var audit = new InMemoryAuthAuditStore();
        using var services = new ServiceCollection().AddSingleton<IFurionAuthAuditStore>(audit).BuildServiceProvider();
        var directory = new FurionUserDirectory(new TestDbContextFactory(database.Options), scopeFactory: services.GetRequiredService<IServiceScopeFactory>());

        await Assert.That(await directory.AssignUserRolesAsync(userId, null, [roleId], cancellationToken)).IsTrue();

        var entry = (await Assert.That(await audit.GetRecentAsync(10, cancellationToken)).HasSingleItem())!;
        await Assert.That(entry.Outcome).IsEqualTo(FurionAuthAuditOutcome.Revoked);
        await Assert.That(entry.UserId).IsEqualTo(userId);
    }

    /// <summary>
    /// 验证目录投影用户与角色并可按标识查找
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserDirectory_ProjectsRowsAndFindsUser(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using (var seed = new FurionIdentityDbContext(database.Options))
        {
            seed.Users.Add(new FurionIdentityUser { Username = "furion", DisplayName = "Admin", Email = "a@x.io", IsEnabled = true });
            seed.Roles.Add(new FurionIdentityRole { Name = "admin", Description = "Built-in" });
            await seed.SaveChangesAsync(cancellationToken);
        }

        var directory = new FurionUserDirectory(new TestDbContextFactory(database.Options));
        var users = await directory.GetUsersAsync(cancellationToken);
        var roles = await directory.GetRolesAsync(cancellationToken);
        var found = await directory.FindUserAsync(1, cancellationToken);

        await Assert.That(users).HasSingleItem();
        await Assert.That(users[0].Username).IsEqualTo("furion");
        await Assert.That(users[0].IsEnabled).IsTrue();
        await Assert.That(roles).HasSingleItem();
        await Assert.That(roles[0].Name).IsEqualTo("admin");
        await Assert.That(found).IsNotNull();
        await Assert.That(found!.Username).IsEqualTo("furion");
        await Assert.That(await directory.FindUserAsync(999, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证目录全量替换并回读用户角色分配
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserDirectory_AssignsAndReadsUserRoles(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using (var seed = new FurionIdentityDbContext(database.Options))
        {
            seed.Users.Add(new FurionIdentityUser { Username = "furion", DisplayName = "Admin", Email = "a@x.io", IsEnabled = true });
            seed.Roles.Add(new FurionIdentityRole { Name = "admin", Description = "Built-in" });
            seed.Roles.Add(new FurionIdentityRole { Name = "ops", Description = "Ops" });
            seed.Users.Add(new FurionIdentityUser { Username = "keeper", DisplayName = "Keeper", Email = "k@x.io", IsEnabled = true });
            await seed.SaveChangesAsync(cancellationToken);
            seed.UserRoles.Add(new FurionIdentityUserRole { UserId = 2, RoleId = 1, TenantId = string.Empty });
            await seed.SaveChangesAsync(cancellationToken);
        }

        var directory = new FurionUserDirectory(new TestDbContextFactory(database.Options));
        await Assert.That(await directory.AssignUserRolesAsync(1, null, [1, 2], cancellationToken)).IsTrue();
        var assigned = await directory.GetUserRolesAsync(1, null, cancellationToken);

        await Assert.That(assigned).Count().IsEqualTo(2);
        await Assert.That(assigned).Contains(row => row.RoleName == "admin");
        await Assert.That(assigned).Contains(row => row.RoleName == "ops");

        await Assert.That(await directory.AssignUserRolesAsync(1, null, [2], cancellationToken)).IsTrue();
        var reassigned = await directory.GetUserRolesAsync(1, null, cancellationToken);

        await Assert.That(reassigned).HasSingleItem();
        await Assert.That(reassigned[0].RoleId).IsEqualTo(2);
        await Assert.That(reassigned[0].RoleName).IsEqualTo("ops");
        await Assert.That(await directory.AssignUserRolesAsync(999, null, [1], cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证按租户替换角色只影响这个租户段
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserDirectory_AssignsRoles_PerTenant(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using (var seed = new FurionIdentityDbContext(database.Options))
        {
            seed.Users.Add(new FurionIdentityUser { Username = "furion", DisplayName = "Admin", IsEnabled = true });
            seed.Roles.Add(new FurionIdentityRole { Name = "admin" });
            seed.Roles.Add(new FurionIdentityRole { Name = "ops" });
            seed.Users.Add(new FurionIdentityUser { Username = "keeper", DisplayName = "Keeper", IsEnabled = true });
            await seed.SaveChangesAsync(cancellationToken);
            seed.UserRoles.Add(new FurionIdentityUserRole { UserId = 2, RoleId = 1, TenantId = string.Empty });
            await seed.SaveChangesAsync(cancellationToken);
        }

        var directory = new FurionUserDirectory(new TestDbContextFactory(database.Options));
        await Assert.That(await directory.AssignUserRolesAsync(1, null, [1], cancellationToken)).IsTrue();
        await Assert.That(await directory.AssignUserRolesAsync(1, "tenant-a", [2], cancellationToken)).IsTrue();
        await Assert.That(() => directory.AssignUserRolesAsync(1, "tenant-a", [1], cancellationToken)).ThrowsExactly<FurionIdentityException>();
        await Assert.That(() => directory.AssignUserRolesAsync(1, "tenant-a", [999], cancellationToken)).ThrowsExactly<FurionIdentityException>();

        var globalRoles = await directory.GetUserRolesAsync(1, null, cancellationToken);
        var tenantARoles = await directory.GetUserRolesAsync(1, "tenant-a", cancellationToken);
        var tenantBRoles = await directory.GetUserRolesAsync(1, "tenant-b", cancellationToken);

        await Assert.That(globalRoles).HasSingleItem();
        await Assert.That(tenantARoles).Count().IsEqualTo(2);
        await Assert.That(tenantARoles.Select(row => row.RoleId).Order().ToArray()).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(tenantBRoles).HasSingleItem();
        await Assert.That(tenantBRoles[0].RoleId).IsEqualTo(1);

        var allRoles = await directory.GetAllUserRolesAsync(1, cancellationToken);
        await Assert.That(allRoles.Select(row => row.RoleId).Order().ToArray()).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证租户上下文过滤用户并拒绝跨租户角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserDirectory_TenantContext_FiltersUsersAndRejectsCrossTenantRoles(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using (var seed = new FurionIdentityDbContext(database.Options))
        {
            seed.Users.Add(new FurionIdentityUser { Username = "global", DisplayName = "Global", IsEnabled = true });
            seed.Users.Add(new FurionIdentityUser { Username = "tenant-a", DisplayName = "Tenant A", TenantId = "tenant-a", IsEnabled = true });
            seed.Users.Add(new FurionIdentityUser { Username = "tenant-b", DisplayName = "Tenant B", TenantId = "tenant-b", IsEnabled = true });
            await seed.SaveChangesAsync(cancellationToken);
        }

        var directory = new FurionUserDirectory(new TestDbContextFactory(database.Options), tenant: new TestTenant("tenant-a"));
        var users = await directory.GetUsersAsync(cancellationToken);

        await Assert.That(users).HasSingleItem();
        await Assert.That(users[0].Username).IsEqualTo("tenant-a");
        await Assert.That(await directory.FindUserAsync(1, cancellationToken)).IsNull();
        await Assert.That(await directory.FindUserAsync(2, cancellationToken)).IsNotNull();
        await Assert.That(async () => await directory.GetUserRolesAsync(2, "tenant-b", cancellationToken)).ThrowsExactly<FurionIdentityException>();
        await Assert.That(() => directory.AssignUserRolesAsync(2, "tenant-b", [], cancellationToken)).ThrowsExactly<FurionIdentityException>();
        await Assert.That(async () => await directory.GetUserRolesAsync(3, "tenant-a", cancellationToken)).ThrowsExactly<FurionIdentityException>();
        await Assert.That(() => directory.AssignUserRolesAsync(3, "tenant-a", [], cancellationToken)).ThrowsExactly<FurionIdentityException>();
    }

    /// <summary>
    /// 创建内存 SQLite 库并建表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>连接句柄与上下文选项</returns>
    private static async Task<MemoryDatabase> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.MigrateAsync(cancellationToken);
        return new MemoryDatabase(connection, options);
    }

    /// <summary>
    /// 内存库句柄
    /// </summary>
    /// <remarks>
    /// 释放时关闭 SQLite 连接。
    /// </remarks>
    /// <param name="Connection">SQLite 内存连接</param>
    /// <param name="Options">上下文选项</param>
    private sealed record MemoryDatabase(SqliteConnection Connection, DbContextOptions<FurionIdentityDbContext> Options) : IAsyncDisposable
    {
        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            await Connection.DisposeAsync();
        }
    }

    /// <summary>
    /// 固定租户上下文
    /// </summary>
    /// <param name="tenantId">租户标识</param>
    private sealed class TestTenant(string tenantId) : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => new(TenantId!);

        /// <inheritdoc />
        public string? TenantId { get; } = tenantId;

        /// <inheritdoc />
        public string? KeyPrefix => TenantId + "@";

        /// <inheritdoc />
        public string QualifyKey(string key) => TenantId + "@" + key;

        /// <inheritdoc />
        public string QualifyPath(string path) => TenantId + "/" + path;
    }
}
