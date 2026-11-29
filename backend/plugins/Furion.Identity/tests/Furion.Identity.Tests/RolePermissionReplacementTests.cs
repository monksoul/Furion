// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;

namespace Furion.Identity.Tests;

/// <summary>
/// 角色权限差分替换与角色删除关联清理的真 EF 测试
/// </summary>
/// <remarks>
/// 权限码没有原生 Identity 对应物，替换必须按差分写入，不能先删后加撞联合主键。
/// 角色表与关联表之间没有外键，删除角色必须在同一保存内清掉用户角色与角色权限关联。
/// 每个用例用独立内存库，用完即释放。
/// </remarks>
public sealed class RolePermissionReplacementTests
{
    /// <summary>
    /// 重叠权限集合按差分替换，保留行不重建
    /// </summary>
    /// <remarks>
    /// 目标集合与现有集合有交集，也同时有删除与新增。
    /// 保留的权限行必须保持未改动状态，不能先删后加。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SetPermissions_RotatesOverlappingSet_KeepsExistingRowsAndDeletesRemoved(CancellationToken cancellationToken)
    {
        await using var database = await MemoryDatabase.CreateAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var service = new FurionIdentityRolePermissionService(db);
        var role = new FurionIdentityRole { Name = "editor" };
        db.Roles.Add(role);
        await db.SaveChangesAsync(cancellationToken);
        await Assert.That(await service.ReplaceAsync(role.Id, ["acme.view", "acme.manage"], cancellationToken)).IsTrue();

        var observed = new List<(string Permission, EntityState State)>();
        db.SavingChanges += (_, _) => observed.AddRange(
            db.ChangeTracker.Entries<FurionIdentityRolePermission>()
                .Select(entry => (entry.Entity.Permission, entry.State))
                .ToArray());

        await Assert.That(await service.ReplaceAsync(role.Id, ["acme.manage", "acme.write"], cancellationToken)).IsTrue();

        await Assert.That(await service.GetPermissionsAsync(role.Id, cancellationToken)).IsEquivalentTo(["acme.manage", "acme.write"], CollectionOrdering.Matching);
        await Assert.That(await db.RolePermissions.CountAsync(link => link.RoleId == role.Id, cancellationToken)).IsEqualTo(2);
        await Assert.That(observed).Contains(("acme.manage", EntityState.Unchanged));
        await Assert.That(observed).Contains(("acme.view", EntityState.Deleted));
        await Assert.That(observed).Contains(("acme.write", EntityState.Added));
        await Assert.That(observed.Any(entry => entry.Permission == "acme.manage" && entry.State is EntityState.Deleted or EntityState.Added)).IsFalse();
    }

    /// <summary>
    /// 空权限集合清空全部权限且角色仍存在
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SetPermissions_ReplacesWithEmpty_ClearsAll(CancellationToken cancellationToken)
    {
        await using var database = await MemoryDatabase.CreateAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var service = new FurionIdentityRolePermissionService(db);
        var role = new FurionIdentityRole { Name = "editor" };
        db.Roles.Add(role);
        await db.SaveChangesAsync(cancellationToken);
        await Assert.That(await service.ReplaceAsync(role.Id, ["acme.view", "acme.manage"], cancellationToken)).IsTrue();

        await Assert.That(await service.ReplaceAsync(role.Id, [], cancellationToken)).IsTrue();

        await Assert.That(await service.GetPermissionsAsync(role.Id, cancellationToken)).IsEmpty();
        await Assert.That(await db.RolePermissions.CountAsync(link => link.RoleId == role.Id, cancellationToken)).IsEqualTo(0);
        await Assert.That(await db.Roles.AnyAsync(candidate => candidate.Id == role.Id, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 未知角色拒绝写入且不改动既有权限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SetPermissions_WithUnknownRole_ReturnsFalseWithoutWrites(CancellationToken cancellationToken)
    {
        await using var database = await MemoryDatabase.CreateAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var service = new FurionIdentityRolePermissionService(db);
        var role = new FurionIdentityRole { Name = "editor" };
        db.Roles.Add(role);
        await db.SaveChangesAsync(cancellationToken);
        await Assert.That(await service.ReplaceAsync(role.Id, ["acme.view"], cancellationToken)).IsTrue();

        await Assert.That(await service.ReplaceAsync(role.Id + 1000, ["acme.manage"], cancellationToken)).IsFalse();

        await Assert.That(await service.GetPermissionsAsync(role.Id, cancellationToken)).IsEquivalentTo(["acme.view"], CollectionOrdering.Matching);
        await Assert.That(await db.RolePermissions.CountAsync(cancellationToken)).IsEqualTo(1);
        await Assert.That(db.ChangeTracker.HasChanges()).IsFalse();
    }

    /// <summary>
    /// 经原生 RoleManager 删除角色时同事务清理用户角色与角色权限关联
    /// </summary>
    /// <remarks>
    /// 角色表没有外键，RoleManager 只删角色行。关联清理必须由角色存储补齐。
    /// 其它角色的关联行不能受影响。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_DeleteAsync_RemovesUserRoleAndPermissionLinks(CancellationToken cancellationToken)
    {
        await using var database = await MemoryDatabase.CreateAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var doomed = new FurionIdentityRole { Name = "doomed" };
        var survivor = new FurionIdentityRole { Name = "survivor" };
        var user = new FurionIdentityUser { Username = "role-member", DisplayName = "Role Member", PasswordHash = "x" };
        db.Roles.AddRange(doomed, survivor);
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        db.UserRoles.Add(new FurionIdentityUserRole { UserId = user.Id, RoleId = doomed.Id, TenantId = string.Empty });
        db.UserRoles.Add(new FurionIdentityUserRole { UserId = user.Id, RoleId = survivor.Id, TenantId = string.Empty });
        db.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = doomed.Id, Permission = "acme.view" });
        db.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = survivor.Id, Permission = "acme.manage" });
        await db.SaveChangesAsync(cancellationToken);

        var roleManager = CreateRoleManager(db);
        var role = await roleManager.FindByIdAsync(doomed.Id.ToString(CultureInfo.InvariantCulture));
        await Assert.That(role).IsNotNull();
        var result = await roleManager.DeleteAsync(role!);

        await Assert.That(result.Succeeded).IsTrue().Because(string.Join("; ", result.Errors.Select(static error => error.Description)));
        await Assert.That(await db.Roles.AnyAsync(candidate => candidate.Id == doomed.Id, cancellationToken)).IsFalse();
        await Assert.That(await db.UserRoles.CountAsync(link => link.RoleId == doomed.Id, cancellationToken)).IsEqualTo(0);
        await Assert.That(await db.RolePermissions.CountAsync(link => link.RoleId == doomed.Id, cancellationToken)).IsEqualTo(0);
        await Assert.That(await db.UserRoles.CountAsync(link => link.RoleId == survivor.Id, cancellationToken)).IsEqualTo(1);
        await Assert.That(await db.RolePermissions.CountAsync(link => link.RoleId == survivor.Id, cancellationToken)).IsEqualTo(1);
    }

    /// <summary>
    /// 创建直接对同一上下文写入的原生角色管理器
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <returns>角色管理器</returns>
    private static RoleManager<FurionIdentityRole> CreateRoleManager(FurionIdentityDbContext db)
        => new(
            new FurionIdentityRoleStore(db),
            [new RoleValidator<FurionIdentityRole>(new IdentityErrorDescriber())],
            new FurionIdentityLookupNormalizer(),
            new IdentityErrorDescriber(),
            NullLogger<RoleManager<FurionIdentityRole>>.Instance);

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
        /// <summary>
        /// 建内存库
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>内存库句柄</returns>
        public static async Task<MemoryDatabase> CreateAsync(CancellationToken cancellationToken)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(cancellationToken);
            var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
            await using var db = new FurionIdentityDbContext(options);
            await db.Database.MigrateAsync(cancellationToken);
            return new MemoryDatabase(connection, options);
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync() => await Connection.DisposeAsync();
    }
}
