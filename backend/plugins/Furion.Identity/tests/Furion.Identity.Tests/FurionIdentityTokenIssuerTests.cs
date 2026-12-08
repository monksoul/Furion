// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Furion.Plugins.Manifest;
using Furion.Plugins.Scope;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Furion.Identity.Tests;

/// <summary>
/// 令牌签发与刷新的测试
/// </summary>
/// <remarks>
/// 签发得到一个访问令牌和一个刷新令牌。
/// 刷新会轮换并吊销旧刷新令牌，刷新令牌只存散列。
/// 停用用户、未知用户和过期刷新令牌都拒绝。
/// </remarks>
public sealed class FurionIdentityTokenIssuerTests
{
    /// <summary>
    /// 测试起始时刻
    /// </summary>
    private static readonly DateTimeOffset s_start = new(2026, 10, 3, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// 验证无有效调用授权时拒绝签发
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IssueAsync_WithoutAuthenticationGrant_ReturnsNull(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var grant = new TestGrantAccessor();
        var issuer = CreateIssuer(db, clock, membership: null, requireGrant: true, grantAccessor: grant);

        await Assert.That(await issuer.IssueAsync("5", null, cancellationToken)).IsNull();

        grant.IsActive = true;
        await Assert.That(await issuer.IssueAsync("5", null, cancellationToken)).IsNotNull();
        grant.IsActive = false;
        await Assert.That(await issuer.IssueAsync("5", null, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证只落库刷新令牌散列并带租户与到期时刻
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IssueAsync_StoresHashedRefreshTokenOnly(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var membership = new InMemoryTenantMembershipStore();
        membership.Add(5, "t1");
        var issuer = CreateIssuer(db, clock, membership);

        var pair = await issuer.IssueAsync("5", "t1", cancellationToken);

        await Assert.That(pair).IsNotNull();
        await Assert.That(pair!.AccessToken.Split('.')).Count().IsEqualTo(3);
        await Assert.That(string.IsNullOrWhiteSpace(pair.RefreshToken)).IsFalse();
        var stored = (await Assert.That(db.RefreshTokens).HasSingleItem())!;
        await Assert.That(stored.TokenHash).IsNotEqualTo(pair.RefreshToken);
        await Assert.That(stored.UserId).IsEqualTo(5);
        await Assert.That(stored.TenantId).IsEqualTo("t1");
        await Assert.That(stored.ExpiresAt).IsEqualTo(s_start.AddDays(7).UtcDateTime);
        await Assert.That(stored.RevokedAt).IsNull();
    }

    /// <summary>
    /// 验证未知用户、停用用户与非数字标识都拒绝签发
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IssueAsync_DisabledOrUnknownUser_ReturnsNull(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        db.Users.Single(user => user.Id == 5).IsEnabled = false;
        await db.SaveChangesAsync(cancellationToken);
        var issuer = CreateIssuer(db, clock);

        await Assert.That(await issuer.IssueAsync("5", null, cancellationToken)).IsNull();
        await Assert.That(await issuer.IssueAsync("999", null, cancellationToken)).IsNull();
        await Assert.That(await issuer.IssueAsync("not-a-number", null, cancellationToken)).IsNull();
        await Assert.That(() => issuer.IssueAsync(" ", null, cancellationToken)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证宿主域用户不是租户成员时拒绝签发租户令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IssueAsync_HostUserNotTenantMember_ReturnsNull(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var issuer = CreateIssuer(db, clock, new InMemoryTenantMembershipStore());

        await Assert.That(await issuer.IssueAsync("5", "tenant-a", cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证租户用户只能取得自己租户的令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IssueAsync_TenantUser_OnlyReceivesOwnTenantToken(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        db.Users.Single(user => user.Id == 5).TenantId = "tenant-a";
        await db.SaveChangesAsync(cancellationToken);
        var issuer = CreateIssuer(db, clock, new InMemoryTenantMembershipStore());

        await Assert.That(await issuer.IssueAsync("5", "tenant-b", cancellationToken)).IsNull();
        await Assert.That(await issuer.IssueAsync("5", null, cancellationToken)).IsNull();
        await Assert.That(await issuer.IssueAsync("5", "tenant-a", cancellationToken)).IsNotNull();
    }

    /// <summary>
    /// 验证续期轮换令牌且旧刷新令牌失效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_RotatesAndRevokesOldToken(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var membership = new InMemoryTenantMembershipStore();
        membership.Add(5, "t1");
        var issuer = CreateIssuer(db, clock, membership);
        var first = await issuer.IssueAsync("5", "t1", cancellationToken);

        var refreshed = await issuer.RefreshAsync(first!.RefreshToken, cancellationToken);

        await Assert.That(refreshed).IsNotNull();
        await Assert.That(refreshed!.RefreshToken).IsNotEqualTo(first.RefreshToken);
        await Assert.That(refreshed.AccessToken).IsNotEqualTo(first.AccessToken);
        await Assert.That(db.RefreshTokens).Count().IsEqualTo(2);
        await Assert.That(db.RefreshTokens.Count(token => token.RevokedAt != null)).IsEqualTo(1);
        await Assert.That(db.RefreshTokens.Select(token => token.TokenHash)).DoesNotContain(refreshed.RefreshToken);
        await Assert.That(await issuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证过期刷新令牌拒绝续期
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_ExpiredToken_ReturnsNull(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var issuer = CreateIssuer(db, clock);
        var pair = await issuer.IssueAsync("5", null, cancellationToken);

        clock.Advance(TimeSpan.FromDays(8));

        await Assert.That(await issuer.RefreshAsync(pair!.RefreshToken, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证轮换不延长绝对上限，滑动有效期未过也拒绝续期
    /// </summary>
    /// <remarks>
    /// 滑动有效期 1 天，绝对有效期 2 天。
    /// 轮换只顺延滑动到期时刻，绝对到期时刻不变。
    /// 超过绝对上限后续期被拒绝。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_Rotation_KeepsAbsoluteDeadline(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var options = new FurionIdentityOptions { RefreshTokenLifetimeDays = 1, RefreshTokenAbsoluteLifetimeDays = 2 };
        var issuer = new FurionIdentityTokenIssuer(db, CreateTokens(clock), new FurionIdentitySettings(options), clock, requireAuthenticationGrant: false);
        var first = await issuer.IssueAsync("5", null, cancellationToken);

        clock.Advance(TimeSpan.FromHours(20));
        var second = await issuer.RefreshAsync(first!.RefreshToken, cancellationToken);
        await Assert.That(second).IsNotNull();
        clock.Advance(TimeSpan.FromHours(20));
        var third = await issuer.RefreshAsync(second!.RefreshToken, cancellationToken);
        await Assert.That(third).IsNotNull();
        await Assert.That(db.RefreshTokens.Select(token => token.AbsoluteExpiresAt).Distinct()).HasSingleItem();

        clock.Advance(TimeSpan.FromHours(9));
        await Assert.That(await issuer.RefreshAsync(third!.RefreshToken, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证签发后被停用的用户不能续期
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_DisabledUser_ReturnsNull(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var issuer = CreateIssuer(db, clock);
        var pair = await issuer.IssueAsync("5", null, cancellationToken);

        db.Users.Single(user => user.Id == 5).IsEnabled = false;
        await db.SaveChangesAsync(cancellationToken);

        await Assert.That(await issuer.RefreshAsync(pair!.RefreshToken, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证未知刷新令牌拒绝续期
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_UnknownToken_ReturnsNull(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);

        await Assert.That(await CreateIssuer(db, clock).RefreshAsync("unknown-token", cancellationToken)).IsNull();
        await Assert.That(() => CreateIssuer(db, clock).RefreshAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证续期沿用首次签发时的租户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_ReissuesWithStoredTenant(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var membership = new InMemoryTenantMembershipStore();
        membership.Add(5, "tenant-a");
        var issuer = CreateIssuer(db, clock, membership);
        var pair = await issuer.IssueAsync("5", "tenant-a", cancellationToken);

        var refreshed = await issuer.RefreshAsync(pair!.RefreshToken, cancellationToken);

        await Assert.That(refreshed).IsNotNull();
        var verified = await CreateTokens(clock).VerifyDetailedAsync(refreshed!.AccessToken, cancellationToken);
        await Assert.That(verified).IsNotNull();
        await Assert.That(verified!.Value.TenantId).IsEqualTo("tenant-a");
    }

    /// <summary>
    /// 验证重放已消耗令牌触发整族吊销并写审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_ReplayConsumedToken_RevokesWholeFamily(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var audit = new InMemoryAuthAuditStore();
        var issuer = CreateIssuer(db, clock, audit);
        var first = await issuer.IssueAsync("5", null, cancellationToken);
        var rotated = await issuer.RefreshAsync(first!.RefreshToken, cancellationToken);

        clock.Advance(TimeSpan.FromSeconds(30));
        await Assert.That(await issuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();

        await Assert.That(await db.Users.AsNoTracking().Where(user => user.Id == 5).Select(user => user.TokenVersion).FirstAsync(cancellationToken)).IsEqualTo(1);
        await Assert.That(await db.RefreshTokens.AsNoTracking().CountAsync(token => token.UserId == 5 && token.RevokedAt != null, cancellationToken)).IsEqualTo(2);
        await Assert.That(await db.RefreshTokens.AsNoTracking().CountAsync(token => token.UserId == 5 && token.ReuseReportedAt != null, cancellationToken)).IsEqualTo(1);
        var entries = await audit.GetRecentAsync(10, cancellationToken);
        var reuse = (await Assert.That(entries).HasSingleItem(entry => entry.Outcome == FurionAuthAuditOutcome.RefreshTokenReuse))!;
        await Assert.That(reuse.UserId).IsEqualTo(5);

        clock.Advance(TimeSpan.FromSeconds(30));
        await Assert.That(await issuer.RefreshAsync(rotated!.RefreshToken, cancellationToken)).IsNull();
        await Assert.That((await audit.GetRecentAsync(10, cancellationToken)).Count(entry => entry.Outcome == FurionAuthAuditOutcome.RefreshTokenReuse)).IsEqualTo(2);
    }

    /// <summary>
    /// 验证同一消耗令牌重复重放不重复整族吊销且只落一条审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_ReplayTwice_DoesNotRepeatFamilyRevoke(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var audit = new InMemoryAuthAuditStore();
        var issuer = CreateIssuer(db, clock, audit);
        var first = await issuer.IssueAsync("5", null, cancellationToken);
        await issuer.RefreshAsync(first!.RefreshToken, cancellationToken);

        clock.Advance(TimeSpan.FromSeconds(30));
        await Assert.That(await issuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();
        await Assert.That(await issuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();

        await Assert.That(await db.Users.AsNoTracking().Where(user => user.Id == 5).Select(user => user.TokenVersion).FirstAsync(cancellationToken)).IsEqualTo(1);
        var entries = await audit.GetRecentAsync(10, cancellationToken);
        await Assert.That(entries).HasSingleItem(entry => entry.Outcome == FurionAuthAuditOutcome.RefreshTokenReuse);
    }

    /// <summary>
    /// 验证重放登记与整族吊销同事务，吊销失败时登记回滚且下次重放仍可吊销
    /// </summary>
    /// <remarks>
    /// 整族吊销失败只返回空，不把故障抛给调用方。
    /// 失败时重放登记必须回滚，否则后续重放会被永久跳过。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_ReplayWhenRevocationFails_RollsBackClaimAndRetriesFamilyRevoke(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var audit = new InMemoryAuthAuditStore();
        var issuer = CreateIssuer(db, clock, audit);
        var first = await issuer.IssueAsync("5", null, cancellationToken);
        await issuer.RefreshAsync(first!.RefreshToken, cancellationToken);
        clock.Advance(TimeSpan.FromSeconds(30));

        await db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER fail_token_version BEFORE UPDATE ON Users BEGIN SELECT RAISE(ABORT, 'injected revocation failure'); END;",
            cancellationToken);
        try
        {
            await Assert.That(await issuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_token_version;", cancellationToken);
        }

        var reuseReported = await db.RefreshTokens.AsNoTracking().CountAsync(token => token.ReuseReportedAt != null, cancellationToken);
        await Assert.That(reuseReported).IsEqualTo(0)
            .Because("a failed family revocation must roll back the reuse claim so the next replay is still detected.");
        await Assert.That(await db.Users.AsNoTracking().Where(user => user.Id == 5).Select(user => user.TokenVersion).FirstAsync(cancellationToken)).IsEqualTo(0);

        await Assert.That(await issuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();
        await Assert.That(await db.Users.AsNoTracking().Where(user => user.Id == 5).Select(user => user.TokenVersion).FirstAsync(cancellationToken)).IsEqualTo(1);
        await Assert.That(await audit.GetRecentAsync(10, cancellationToken)).HasSingleItem(entry => entry.Outcome == FurionAuthAuditOutcome.RefreshTokenReuse);
    }

    /// <summary>
    /// 验证整族吊销只波及重放用户，其他用户的活跃刷新令牌不受影响
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_ReplayDoesNotTouchOtherUsers(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(2);
        var audit = new InMemoryAuthAuditStore();
        var issuer = CreateIssuer(db, clock, audit);
        var alice = await issuer.IssueAsync("1", null, cancellationToken);
        var bob = await issuer.IssueAsync("2", null, cancellationToken);
        var aliceRotated = await issuer.RefreshAsync(alice!.RefreshToken, cancellationToken);

        clock.Advance(TimeSpan.FromSeconds(30));
        await Assert.That(await issuer.RefreshAsync(alice.RefreshToken, cancellationToken)).IsNull();

        var bobRefreshed = await issuer.RefreshAsync(bob!.RefreshToken, cancellationToken);
        await Assert.That(bobRefreshed).IsNotNull();
        await Assert.That(await db.Users.AsNoTracking().Where(user => user.Id == 2).Select(user => user.TokenVersion).FirstAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(await issuer.RefreshAsync(aliceRotated!.RefreshToken, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证并发重放同一已消耗令牌只触发一次整族吊销与一条审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_ConcurrentReplays_RevokeOnlyOnce(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        var audit = new InMemoryAuthAuditStore();
        var firstConnection = new SqliteConnection("Data Source=furion-reuse-concurrent;Mode=Memory;Cache=Shared");
        var secondConnection = new SqliteConnection("Data Source=furion-reuse-concurrent;Mode=Memory;Cache=Shared");
        await firstConnection.OpenAsync(cancellationToken);
        await secondConnection.OpenAsync(cancellationToken);
        try
        {
            await using var firstDb = new FurionIdentityDbContext(new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(firstConnection).Options);
            await using var secondDb = new FurionIdentityDbContext(new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(secondConnection).Options);
            await firstDb.Database.MigrateAsync(cancellationToken);
            firstDb.Users.Add(new FurionIdentityUser { Id = 5, Username = "seed5", DisplayName = "seed", PasswordHash = "seed" });
            await firstDb.SaveChangesAsync(cancellationToken);
            var firstIssuer = CreateIssuer(firstDb, clock, audit);
            var secondIssuer = CreateIssuer(secondDb, clock, audit);
            var pair = await firstIssuer.IssueAsync("5", null, cancellationToken);
            await firstIssuer.RefreshAsync(pair!.RefreshToken, cancellationToken);

            clock.Advance(TimeSpan.FromSeconds(30));
            var results = await Task.WhenAll(
                firstIssuer.RefreshAsync(pair.RefreshToken, cancellationToken),
                secondIssuer.RefreshAsync(pair.RefreshToken, cancellationToken));

            await Assert.That(results).All(result => result == null);
            await Assert.That(await firstDb.Users.AsNoTracking().Where(user => user.Id == 5).Select(user => user.TokenVersion).FirstAsync(cancellationToken)).IsEqualTo(1);
            await Assert.That(await firstDb.RefreshTokens.AsNoTracking().CountAsync(token => token.ReuseReportedAt != null, cancellationToken)).IsEqualTo(1);
            var entries = await audit.GetRecentAsync(10, cancellationToken);
            await Assert.That(entries).HasSingleItem(entry => entry.Outcome == FurionAuthAuditOutcome.RefreshTokenReuse);
        }
        finally
        {
            await firstConnection.DisposeAsync();
            await secondConnection.DisposeAsync();
        }
    }

    /// <summary>
    /// 验证刷新令牌模型按用户标识建有索引
    /// </summary>
    [Test]
    public async Task RefreshTokens_ModelHasUserIdIndex()
    {
        using var db = CreateContext(5);

        var entityType = db.Model.FindEntityType(typeof(FurionIdentityRefreshToken));

        await Assert.That(entityType).IsNotNull();
        await Assert.That(entityType!.GetIndexes().FirstOrDefault(index => index.Properties.Any(property => property.Name == nameof(FurionIdentityRefreshToken.UserId)))).IsNotNull();
    }

    /// <summary>
    /// 验证吊销同时让既有访问令牌与刷新令牌失效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RevokeAll_InvalidatesAccessAndRefreshTokens(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var tokens = CreateTokens(clock);
        var issuer = new FurionIdentityTokenIssuer(db, tokens, new FurionIdentitySettings(new FurionIdentityOptions()), clock, requireAuthenticationGrant: false);
        var gate = new FurionIdentityAuthenticationGate(tokens, db, new HostTenant());
        var pair = await issuer.IssueAsync("5", null, cancellationToken);

        await Assert.That(await gate.ValidateTokenAsync(pair!.AccessToken, cancellationToken)).IsNotNull();

        await new FurionIdentityTokenRevoker(db).RevokeAllAsync("5", cancellationToken);

        await Assert.That(await gate.ValidateTokenAsync(pair.AccessToken, cancellationToken)).IsNull();
        await Assert.That(await issuer.RefreshAsync(pair.RefreshToken, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证宽限期内重提刷新令牌被当作重试且不吊销整族
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_LegitimateRetryWithinGrace_DoesNotRevokeFamily(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var audit = new InMemoryAuthAuditStore();
        var issuer = CreateIssuer(db, clock, audit);
        var first = await issuer.IssueAsync("5", null, cancellationToken);
        var rotated = await issuer.RefreshAsync(first!.RefreshToken, cancellationToken);
        await Assert.That(rotated).IsNotNull();

        await Assert.That(await issuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();

        await Assert.That(await db.Users.AsNoTracking().Where(user => user.Id == 5).Select(user => user.TokenVersion).FirstAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(await db.RefreshTokens.AsNoTracking().CountAsync(token => token.ReuseReportedAt != null, cancellationToken)).IsEqualTo(0);
        await Assert.That(await audit.GetRecentAsync(10, cancellationToken)).DoesNotContain(entry => entry.Outcome == FurionAuthAuditOutcome.RefreshTokenReuse);
        await Assert.That(await issuer.RefreshAsync(rotated!.RefreshToken, cancellationToken)).IsNotNull();
    }

    /// <summary>
    /// 验证宽限期内另一个客户端重提已消耗令牌会吊销整族
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAsync_GraceReplayFromDifferentClient_RevokesFamily(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(5);
        var audit = new InMemoryAuthAuditStore();
        var issuer = CreateIssuer(db, clock, audit, CreateClientAccessor("10.0.0.1", "client-a"));
        var first = await issuer.IssueAsync("5", null, cancellationToken);
        var rotated = await issuer.RefreshAsync(first!.RefreshToken, cancellationToken);
        await Assert.That(rotated).IsNotNull();

        var otherClientIssuer = CreateIssuer(db, clock, audit, CreateClientAccessor("10.0.0.2", "client-b"));
        await Assert.That(await otherClientIssuer.RefreshAsync(first.RefreshToken, cancellationToken)).IsNull();

        await Assert.That(await db.RefreshTokens.AsNoTracking().CountAsync(token => token.ReuseReportedAt != null, cancellationToken)).IsEqualTo(1);
        await Assert.That(await audit.GetRecentAsync(10, cancellationToken)).Contains(entry => entry.Outcome == FurionAuthAuditOutcome.RefreshTokenReuseFromOtherClient);
        await Assert.That(await otherClientIssuer.RefreshAsync(rotated!.RefreshToken, cancellationToken)).IsNull()
            .Because("a grace replay from another client must revoke the whole token family.");
    }

    /// <summary>
    /// 创建带客户端地址与用户代理的请求上下文访问器
    /// </summary>
    /// <param name="address">客户端地址</param>
    /// <param name="userAgent">用户代理</param>
    /// <returns>HTTP 上下文访问器</returns>
    private static IHttpContextAccessor CreateClientAccessor(string address, string userAgent)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        context.Request.Headers.UserAgent = userAgent;
        return new HttpContextAccessor { HttpContext = context };
    }

    /// <summary>
    /// 验证角色声明使用短名而不是长 URI
    /// </summary>
    /// <remarks>
    /// 角色声明名必须取短名，否则角色多时令牌会超出长度上限。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IssueAsync_EmitsShortRoleClaimName(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(s_start);
        using var db = CreateContext(1);
        var role = new FurionIdentityRole { Name = "Ops" };
        db.Roles.Add(role);
        await db.SaveChangesAsync(cancellationToken);
        db.UserRoles.Add(new FurionIdentityUserRole { UserId = 1, RoleId = role.Id, TenantId = string.Empty });
        await db.SaveChangesAsync(cancellationToken);
        var issuer = CreateIssuer(db, clock);

        var pair = await issuer.IssueAsync("1", null, cancellationToken);

        var payload = DecodePayload(pair!.AccessToken);
        await Assert.That(payload).Contains("\"role\"");
        await Assert.That(payload).Contains("Ops");
        await Assert.That(payload).DoesNotContain("schemas.microsoft.com");
    }

    /// <summary>
    /// 解出 JWT 载荷文本
    /// </summary>
    /// <param name="token">JWT</param>
    /// <returns>载荷 JSON 文本</returns>
    private static string DecodePayload(string token)
    {
        var segment = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        var padding = segment.Length % 4 == 0 ? string.Empty : new string('=', 4 - (segment.Length % 4));
        return Encoding.UTF8.GetString(Convert.FromBase64String(segment + padding));
    }

    /// <summary>
    /// 创建令牌签发器
    /// </summary>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="clock">测试时钟</param>
    /// <param name="membership">租户成员关系存储，空表示不允许任何租户</param>
    /// <param name="requireGrant">是否要求认证方式调用授权，默认假</param>
    /// <param name="grantAccessor">签发授权读取面替身，空表示无授权可读</param>
    /// <returns>令牌签发器</returns>
    private static FurionIdentityTokenIssuer CreateIssuer(FurionIdentityDbContext db, TimeProvider clock, IFurionTenantMembershipStore? membership = null, bool requireGrant = false, IFurionAuthenticationGrantAccessor? grantAccessor = null)
        => new(db, CreateTokens(clock), new FurionIdentitySettings(new FurionIdentityOptions()), clock, membership: membership, requireAuthenticationGrant: requireGrant, grantAccessor: grantAccessor);

    /// <summary>
    /// 创建带审计落库的令牌签发器
    /// </summary>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="clock">测试时钟</param>
    /// <param name="audit">登录审计存储</param>
    /// <param name="httpContextAccessor">HTTP 上下文访问器，默认空表示携带的客户端指纹为空</param>
    /// <returns>令牌签发器</returns>
    private static FurionIdentityTokenIssuer CreateIssuer(FurionIdentityDbContext db, TimeProvider clock, IFurionAuthAuditStore audit, IHttpContextAccessor? httpContextAccessor = null)
        => new(db, CreateTokens(clock), new FurionIdentitySettings(new FurionIdentityOptions()), clock, audit, httpContextAccessor, new StubPluginIdentity("furion-identity"), requireAuthenticationGrant: false);

    /// <summary>
    /// 创建令牌服务
    /// </summary>
    /// <param name="clock">测试时钟</param>
    /// <returns>令牌服务</returns>
    private static FurionIdentityTokenService CreateTokens(TimeProvider clock)
        => new(Secret("issuer-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity", timeProvider: clock);

    /// <summary>
    /// 创建已应用迁移的内存库上下文并预置用户
    /// </summary>
    /// <param name="seedUserId">预置用户数</param>
    /// <returns>数据库上下文</returns>
    private static FurionIdentityDbContext CreateContext(int seedUserId)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        var context = new FurionIdentityDbContext(options);
        context.Database.Migrate();
        for (var id = 1; id <= seedUserId; id++)
        {
            context.Users.Add(new FurionIdentityUser { Id = id, Username = "seed" + id, DisplayName = "seed", PasswordHash = "seed" });
        }

        context.SaveChanges();
        return context;
    }

    /// <summary>
    /// 宿主域租户上下文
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
    /// 测试用插件身份
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    private sealed class StubPluginIdentity(string pluginId) : IFurionPluginIdentity
    {
        /// <inheritdoc />
        public string PluginId { get; } = pluginId;

        /// <inheritdoc />
        public FurionPluginMountSlot Mount => FurionPluginMountSlot.Plugin;

        /// <inheritdoc />
        public string? BasePath => null;

        /// <inheritdoc />
        public string PublicPrefix => "/furion/" + PluginId;

        /// <inheritdoc />
        public bool IsInstalled => true;

        /// <inheritdoc />
        public FurionPluginManifest? Manifest => null;
    }

    /// <summary>
    /// 由种子生成合法的签名密钥
    /// </summary>
    /// <param name="seed">种子文本</param>
    /// <returns>种子摘要的 base64 密钥</returns>
    private static string Secret(string seed) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(seed)));

    /// <summary>
    /// 可开启的签发授权替身
    /// </summary>
    private sealed class TestGrantAccessor : IFurionAuthenticationGrantAccessor
    {
        /// <inheritdoc />
        public bool IsActive { get; set; }
    }
}
