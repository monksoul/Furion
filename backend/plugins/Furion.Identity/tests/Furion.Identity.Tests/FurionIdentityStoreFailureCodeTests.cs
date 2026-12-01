// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Tests;

/// <summary>
/// 存储写入失败的已登记错误码测试
/// </summary>
/// <remarks>
/// 数据库写入冲突必须落到稳定错误码，不能只出现在异常描述中。
/// </remarks>
public sealed class FurionIdentityStoreFailureCodeTests
{
    /// <summary>
    /// 验证用户表写入冲突映射到稳定错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserStore_DbFailure_MapsToStableCode(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.EnsureCreatedAsync(cancellationToken);
        var store = new FurionIdentityUserStore(db);
        var entity = new FurionIdentityUser { Username = "duplicate", DisplayName = "D", PasswordHash = "x" };
        var first = await store.CreateAsync(entity, cancellationToken);
        await Assert.That(first.Succeeded).IsTrue();

        db.Entry(entity).State = EntityState.Detached;
        var second = await store.CreateAsync(new FurionIdentityUser { Id = entity.Id, Username = "duplicate-2", DisplayName = "D2", PasswordHash = "x" }, cancellationToken);

        await Assert.That(second.Succeeded).IsFalse();
        await Assert.That(second.Errors.Select(static error => error.Code)).Contains("user.store_write_failed");
    }

    /// <summary>
    /// 验证角色表写入冲突不泄露数据库驱动原始消息
    /// </summary>
    /// <remarks>
    /// 客户端只看到固定文案。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_DbFailure_DoesNotLeakProviderMessage(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.EnsureCreatedAsync(cancellationToken);
        var store = new FurionIdentityRoleStore(db);
        var role = new FurionIdentityRole { Name = "duplicate-role" };
        var first = await store.CreateAsync(role, cancellationToken);
        await Assert.That(first.Succeeded).IsTrue();

        db.Entry(role).State = EntityState.Detached;
        var second = await store.CreateAsync(new FurionIdentityRole { Id = role.Id, Name = "duplicate-role-2" }, cancellationToken);

        await Assert.That(second.Succeeded).IsFalse();
        var error = (await Assert.That(second.Errors).HasSingleItem(candidate => candidate.Code == "role.store_write_failed"))!;
        await Assert.That(error.Description).DoesNotContain("UNIQUE", StringComparison.OrdinalIgnoreCase);
        await Assert.That(error.Description).DoesNotContain("Sqlite", StringComparison.OrdinalIgnoreCase);
        await Assert.That(error.Description).DoesNotContain("constraint", StringComparison.OrdinalIgnoreCase);
        await Assert.That(error.Description).IsEqualTo("The role could not be saved because of a storage conflict; retry the action.");
    }
}
