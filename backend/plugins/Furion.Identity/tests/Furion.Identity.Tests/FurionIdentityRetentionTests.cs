// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份数据保留清理与时钟注入的测试
/// </summary>
/// <remarks>
/// 清理删除已吊销和已过期的刷新令牌，以及超过保留期的登录审计。
/// 两次清理间隔不足时跳过第二次。
/// 吊销时刻和清理判定都取自注入的时钟，不等待真实时间。
/// 数据库用内存 SQLite，用完即释放。
/// </remarks>
public sealed class FurionIdentityRetentionTests
{
    /// <summary>
    /// 验证清理保留一个重放检测窗口内的已吊销刷新令牌，删除已过期令牌与超保留期审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PruneAsync_RemovesRevokedExpiredTokensAndOldAudits(CancellationToken cancellationToken)
    {
        var now = new DateTimeOffset(2030, 6, 1, 0, 0, 0, TimeSpan.Zero);
        await using var database = await CreateMemoryDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        Seed(db, now);
        await db.SaveChangesAsync(cancellationToken);

        var retention = new FurionIdentityRetention(new FurionIdentitySettings(new FurionIdentityOptions { AuthAuditRetentionDays = 30 }), new FakeTimeProvider(now));
        await retention.PruneAsync(db, cancellationToken);
        db.ChangeTracker.Clear();

        var hashes = (await db.RefreshTokens.Select(token => token.TokenHash).ToListAsync(cancellationToken)).Order(StringComparer.Ordinal).ToList();
        await Assert.That(hashes).IsEquivalentTo(["active", "revoked"], CollectionOrdering.Matching);
        await Assert.That(await db.AuthAudits.CountAsync(cancellationToken)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证最小清理间隔内不再执行第二次清理，间隔过后恢复
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PruneAsync_WithinMinimumInterval_SkipsSecondRun(CancellationToken cancellationToken)
    {
        var now = new DateTimeOffset(2030, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var time = new FakeTimeProvider(now);
        await using var database = await CreateMemoryDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        Seed(db, now);
        await db.SaveChangesAsync(cancellationToken);

        var retention = new FurionIdentityRetention(new FurionIdentitySettings(new FurionIdentityOptions { AuthAuditRetentionDays = 30 }), time);
        await retention.PruneAsync(db, cancellationToken);
        db.ChangeTracker.Clear();

        db.AuthAudits.Add(NewAudit(now.UtcDateTime.AddDays(-40)));
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();

        time.Advance(TimeSpan.FromMinutes(30));
        await retention.PruneAsync(db, cancellationToken);
        await Assert.That(await db.AuthAudits.CountAsync(cancellationToken)).IsEqualTo(2);

        time.Advance(TimeSpan.FromHours(2));
        await retention.PruneAsync(db, cancellationToken);
        await Assert.That(await db.AuthAudits.CountAsync(cancellationToken)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证吊销时刻取自注入的时钟并写一条已吊销审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RevokeAllAsync_UsesInjectedTimeProvider(CancellationToken cancellationToken)
    {
        var now = new DateTimeOffset(2031, 1, 2, 3, 4, 5, TimeSpan.Zero);
        await using var database = await CreateMemoryDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        db.Users.Add(new FurionIdentityUser { Username = "u", DisplayName = "U", PasswordHash = "x" });
        db.RefreshTokens.Add(new FurionIdentityRefreshToken { UserId = 1, TokenHash = "active", ExpiresAt = now.UtcDateTime.AddDays(1) });
        await db.SaveChangesAsync(cancellationToken);
        var audit = new InMemoryAuthAuditStore();

        await new FurionIdentityTokenRevoker(db, new FakeTimeProvider(now), audit).RevokeAllAsync("1", cancellationToken);
        db.ChangeTracker.Clear();

        await Assert.That(await db.RefreshTokens.Select(token => token.RevokedAt).SingleAsync(cancellationToken)).IsEqualTo(now.UtcDateTime);
        await Assert.That(await db.Users.Where(user => user.Id == 1).Select(user => user.TokenVersion).SingleAsync(cancellationToken)).IsEqualTo(1);
        var entry = (await Assert.That(await audit.GetRecentAsync(10, cancellationToken)).HasSingleItem())!;
        await Assert.That(entry.Outcome).IsEqualTo(FurionAuthAuditOutcome.Revoked);
        await Assert.That(entry.Username).IsEqualTo("u");
        await Assert.That(entry.TimestampUtc).IsEqualTo(now);
    }

    /// <summary>
    /// 预置一条启用刷新令牌、一条已吊销、一条已过期与一条超期审计
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="now">当前时刻</param>
    private static void Seed(FurionIdentityDbContext db, DateTimeOffset now)
    {
        db.Users.Add(new FurionIdentityUser { Username = "u", DisplayName = "U", PasswordHash = "x" });
        db.RefreshTokens.Add(new FurionIdentityRefreshToken { UserId = 1, TokenHash = "active", ExpiresAt = now.UtcDateTime.AddDays(1) });
        db.RefreshTokens.Add(new FurionIdentityRefreshToken { UserId = 1, TokenHash = "revoked", ExpiresAt = now.UtcDateTime.AddDays(1), RevokedAt = now.UtcDateTime.AddHours(-1) });
        db.RefreshTokens.Add(new FurionIdentityRefreshToken { UserId = 1, TokenHash = "expired", ExpiresAt = now.UtcDateTime.AddHours(-1) });
        db.AuthAudits.Add(NewAudit(now.UtcDateTime.AddDays(-1)));
        db.AuthAudits.Add(NewAudit(now.UtcDateTime.AddDays(-31)));
    }

    /// <summary>
    /// 造一条登录审计
    /// </summary>
    /// <param name="timestampUtc">发生时刻 UTC</param>
    /// <returns>登录审计实体</returns>
    private static FurionIdentityAuthAudit NewAudit(DateTime timestampUtc) => new()
    {
        TimestampUtc = timestampUtc,
        ProviderId = "p",
        Username = "u",
        Outcome = FurionAuthAuditOutcome.Succeeded,
    };

    /// <summary>
    /// 建内存 SQLite 库并迁移
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>连接句柄与上下文选项</returns>
    private static async Task<MemoryDatabase> CreateMemoryDatabaseAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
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
}
