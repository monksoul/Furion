// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份管理面时间字段口径的测试
/// </summary>
/// <remarks>
/// SQLite 回读的时间没有 Kind，管理面必须统一成 UTC。
/// 跨插件用户目录已按 UTC 输出，两处语义必须一致。
/// </remarks>
public sealed class FurionIdentityTimestampTests
{
    /// <summary>
    /// 验证用户管理面读出的创建时间是 UTC
    /// </summary>
    [Test]
    public async Task ReadUser_CreatedAtIsUtc()
    {
        using var db = CreateContext();
        var user = new FurionIdentityUser
        {
            Username = "timestamp-user",
            DisplayName = "Timestamp"
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var savedCreatedAt = DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc);

        var reader = new FurionIdentityUserReader(db);
        var found = await reader.FindAsync(user.Id, tenantId: null);
        var listed = await reader.ListAsync(tenantId: null, page: 1, pageSize: 10);

        await Assert.That(found).IsNotNull();
        await Assert.That(found!.CreatedAt.Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That(found.CreatedAt).IsEqualTo(savedCreatedAt);
        await Assert.That(listed.Items.Single().CreatedAt.Kind).IsEqualTo(DateTimeKind.Utc);
    }

    /// <summary>
    /// 验证角色管理面读出的创建时间是 UTC
    /// </summary>
    [Test]
    public async Task ReadRole_CreatedAtIsUtc()
    {
        using var db = CreateContext();
        var role = new FurionIdentityRole
        {
            Name = "timestamp-role"
        };
        db.Roles.Add(role);
        await db.SaveChangesAsync();
        var savedCreatedAt = DateTime.SpecifyKind(role.CreatedAt, DateTimeKind.Utc);

        var reader = new FurionIdentityRoleReader(db);
        var found = await reader.FindAsync(role.Id);
        var listed = await reader.ListAsync(page: 1, pageSize: 10);

        await Assert.That(found).IsNotNull();
        await Assert.That(found!.CreatedAt.Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That(found.CreatedAt).IsEqualTo(savedCreatedAt);
        await Assert.That(listed.Items.Single().CreatedAt.Kind).IsEqualTo(DateTimeKind.Utc);
    }

    /// <summary>
    /// 创建已完成迁移的内存数据库上下文
    /// </summary>
    /// <returns>数据库上下文</returns>
    private static FurionIdentityDbContext CreateContext()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        var context = new FurionIdentityDbContext(options);
        context.Database.Migrate();
        return context;
    }
}
