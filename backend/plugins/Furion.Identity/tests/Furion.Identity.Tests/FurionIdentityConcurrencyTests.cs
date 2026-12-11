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
using System.Data.Common;

namespace Furion.Identity.Tests;

/// <summary>
/// 用户写入的并发冲突处理
/// </summary>
/// <remarks>
/// 用户表的令牌版本与启用状态是并发令牌，两个操作同时改一行时只有一个能成功。
/// 失败的一方必须拿到身份域冲突异常，而不是把数据库异常漏成 500。
/// </remarks>
public sealed class FurionIdentityConcurrencyTests
{
    /// <summary>
    /// 验证并发写同一用户时抛身份域冲突异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateAsync_ConcurrentTokenVersionChange_ThrowsConcurrentUpdate(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-concurrency-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        try
        {
            await using var first = CreateContext(databasePath);
            await using var second = CreateContext(databasePath);

            var accounts = CreateAccountService(first);
            var id = await accounts.CreateAsync("concurrent", "Concurrent", null, "Passw0rd!", null, cancellationToken);

            var tracked = await second.Users.SingleAsync(user => user.Id == id, cancellationToken);
            await Assert.That(tracked.TokenVersion).IsEqualTo(0);
            _ = await first.Database.ExecuteSqlRawAsync("UPDATE Users SET TokenVersion = TokenVersion + 1 WHERE Id = {0}", [id], cancellationToken);

            var secondAccounts = CreateAccountService(second);
            var exception = (await Assert.That(() => secondAccounts.UpdateAsync(id, null, "Renamed", null, true, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

            await Assert.That(exception.Code).IsEqualTo("user.concurrent_update");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 验证两个过期上下文连续自增失败次数不丢更新
    /// </summary>
    /// <remarks>
    /// 失败次数必须原子自增，两个上下文各自写回会丢掉一次计数。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IncrementAccessFailedCountAsync_StaleContexts_DoesNotLoseUpdates(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-failed-count-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        try
        {
            await using var first = CreateContext(databasePath);
            await using var second = CreateContext(databasePath);
            var accounts = CreateAccountService(first);
            var id = await accounts.CreateAsync("failed-count", "Failed Count", null, "Passw0rd!", null, cancellationToken);

            var trackedFirst = await first.Users.SingleAsync(user => user.Id == id, cancellationToken);
            var trackedSecond = await second.Users.SingleAsync(user => user.Id == id, cancellationToken);
            var firstStore = new FurionIdentityUserStore(first);
            var secondStore = new FurionIdentityUserStore(second);

            _ = await firstStore.IncrementAccessFailedCountAsync(trackedFirst, cancellationToken);
            var reported = await secondStore.IncrementAccessFailedCountAsync(trackedSecond, cancellationToken);
            var persisted = await first.Users.AsNoTracking().Where(user => user.Id == id).Select(user => user.AccessFailedCount).FirstAsync(cancellationToken);

            await Assert.That(reported).IsEqualTo(2)
                .Because("a stale context must not overwrite the increment performed by another context.");
            await Assert.That(persisted).IsEqualTo(2);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 验证重置口令时吊销失败会随事务回滚，旧口令仍有效
    /// </summary>
    /// <remarks>
    /// 口令写入与令牌吊销必须同一事务，否则吊销失败会留下仍可登录的旧口令。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResetPassword_WhenTokenRevocationFails_RollsBackPassword(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-reset-rollback-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        try
        {
            await using var db = CreateContext(databasePath);
            var accounts = CreateAccountService(db, new ThrowingRevoker());
            var id = await accounts.CreateAsync("reset-rollback", "Reset Rollback", null, "Passw0rd!", null, cancellationToken);

            var failure = (await Assert.That(async () => await accounts.ResetPasswordAsync(id, null, "Another1!Password", cancellationToken)).ThrowsExactly<InvalidOperationException>())!;
            await Assert.That(failure.Message).Contains("revoke", StringComparison.OrdinalIgnoreCase);

            var stored = await db.Users.AsNoTracking().SingleAsync(user => user.Id == id, cancellationToken);
            var hasher = new PasswordHasher<FurionIdentityUser>();
            await Assert.That(hasher.VerifyHashedPassword(stored, stored.PasswordHash, "Passw0rd!")).IsNotEqualTo(PasswordVerificationResult.Failed)
                .Because("a failed revocation must roll the password reset back.");
            await Assert.That(stored.MustChangePassword).IsFalse();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 验证停用账号时令牌吊销失败会回滚停用状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateAsync_DisableWhenTokenRevocationFails_RollsBackDisable(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-disable-rollback-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        try
        {
            int userId;
            await using (var db = CreateContext(databasePath))
            {
                var accounts = CreateAccountService(db);
                userId = await accounts.CreateAsync("disable-rollback", "Disable Rollback", null, "Passw0rd!", null, cancellationToken);
                _ = await accounts.CreateAsync("disable-rollback-2", "Disable Rollback 2", null, "Passw0rd!", null, cancellationToken);
                var failing = CreateAccountService(db, new ThrowingRevoker());
                _ = (await Assert.That(() => failing.UpdateAsync(userId, null, "Disable Rollback", null, false, cancellationToken)).ThrowsExactly<InvalidOperationException>())!;
            }

            await using var verify = CreateContext(databasePath);
            var stored = await verify.Users.SingleAsync(user => user.Id == userId, cancellationToken);
            await Assert.That(stored.IsEnabled).IsTrue()
                .Because("a failed token revocation must roll back the disable write.");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证替换角色时令牌吊销失败会回滚角色关联
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReplaceUserRoles_WhenTokenRevocationFails_RollsBackRoleLinks(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-role-rollback-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        try
        {
            int userId;
            int firstRoleId;
            int secondRoleId;
            await using (var db = CreateContext(databasePath))
            {
                userId = await CreateAccountService(db).CreateAsync("role-rollback", "Role Rollback", null, "Passw0rd!", null, cancellationToken);
                var first = new FurionIdentityRole { Name = "rollback-a", CreatedAt = DateTime.UtcNow };
                var second = new FurionIdentityRole { Name = "rollback-b", CreatedAt = DateTime.UtcNow };
                db.Roles.AddRange(first, second);
                await db.SaveChangesAsync(cancellationToken);
                firstRoleId = first.Id;
                secondRoleId = second.Id;

                await FurionIdentityUserRoleWriter.ReplaceAsync(db, userId, null, [firstRoleId], TimeProvider.System, audit: null, cancellationToken);
                db.ChangeTracker.Clear();
                _ = await db.Database.ExecuteSqlRawAsync(
                    "CREATE TRIGGER block_token_version BEFORE UPDATE OF TokenVersion ON Users BEGIN SELECT RAISE(ABORT, 'revocation blocked'); END;",
                    cancellationToken);

                _ = (await Assert.That(() => FurionIdentityUserRoleWriter.ReplaceAsync(db, userId, null, [secondRoleId], TimeProvider.System, audit: null, cancellationToken)).Throws<SqliteException>())!;
            }

            await using var verify = CreateContext(databasePath);
            var links = await verify.UserRoles.Where(link => link.UserId == userId).ToListAsync(cancellationToken);
            await Assert.That(links.Count).IsEqualTo(1);
            await Assert.That(links[0].RoleId).IsEqualTo(firstRoleId)
                .Because("a failed token revocation must roll back the role replacement.");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证两个并发删除请求不会把启用用户数归零
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_TwoLastEnabledUsersConcurrently_KeepsAtLeastOneEnabled(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-delete-guard-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        try
        {
            await using (var seed = CreateContext(databasePath))
            {
                var accounts = CreateAccountService(seed);
                _ = await accounts.CreateAsync("first-guard", "First Guard", null, "Passw0rd!", null, cancellationToken);
                _ = await accounts.CreateAsync("second-guard", "Second Guard", null, "Passw0rd!", null, cancellationToken);
            }

            using var countBarrier = new CountdownEvent(2);
            await using var first = CreateContext(databasePath, new CountBarrierInterceptor(countBarrier));
            await using var second = CreateContext(databasePath, new CountBarrierInterceptor(countBarrier));
            var firstStore = new FurionIdentityUserStore(first);
            var secondStore = new FurionIdentityUserStore(second);
            var firstUser = await first.Users.SingleAsync(user => user.Username == "first-guard", cancellationToken);
            var secondUser = await second.Users.SingleAsync(user => user.Username == "second-guard", cancellationToken);

            var results = await Task.WhenAll(
                firstStore.DeleteAsync(firstUser, cancellationToken),
                secondStore.DeleteAsync(secondUser, cancellationToken));

            await Assert.That(results.Count(result => result.Succeeded)).IsLessThanOrEqualTo(1)
                .Because("only one of two concurrent deletes may pass the last-enabled-user guard");

            await using var verify = CreateContext(databasePath);
            await Assert.That(await verify.Users.CountAsync(user => user.IsEnabled, cancellationToken)).IsGreaterThanOrEqualTo(1)
                .Because("concurrent deletes must not remove every enabled user");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 让两个并发删除先一起完成启用用户计数，再继续删除
    /// </summary>
    /// <param name="countBarrier">计数屏障，两个计数都完成后放行</param>
    private sealed class CountBarrierInterceptor(CountdownEvent countBarrier) : DbCommandInterceptor
    {
        /// <inheritdoc />
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("COUNT(*)", StringComparison.OrdinalIgnoreCase))
            {
                countBarrier.Signal();
                await Task.Run(countBarrier.Wait, cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return result;
        }
    }

    /// <summary>
    /// 删除临时目录，失败时忽略
    /// </summary>
    /// <param name="directory">目录路径</param>
    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }

    /// <summary>
    /// 用原生用户管理器组装账号服务
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="revoker">令牌吊销器，默认空表示用不吊销的替身</param>
    /// <returns>账号服务</returns>
    private static FurionIdentityAccountService CreateAccountService(FurionIdentityDbContext db, IFurionTokenRevoker? revoker = null)
    {
        var userManager = new UserManager<FurionIdentityUser>(
            new FurionIdentityUserStore(db),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<FurionIdentityUser>(),
            [new UserValidator<FurionIdentityUser>(new IdentityErrorDescriber())],
            [new PasswordValidator<FurionIdentityUser>(new IdentityErrorDescriber()), new FurionIdentityPasswordHardLimitValidator()],
            new FurionIdentityLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<FurionIdentityUser>>.Instance);
        return new FurionIdentityAccountService(userManager, db, revoker ?? new NoopRevoker());
    }

    /// <summary>
    /// 创建指向库文件的上下文并迁移
    /// </summary>
    /// <param name="databasePath">库文件路径</param>
    /// <returns>数据库上下文</returns>
    private static FurionIdentityDbContext CreateContext(string databasePath)
    {
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
        var context = new FurionIdentityDbContext(options);
        context.Database.Migrate();
        return context;
    }

    /// <summary>
    /// 创建指向库文件并安装命令拦截器的上下文
    /// </summary>
    /// <param name="databasePath">库文件路径</param>
    /// <param name="interceptor">命令拦截器</param>
    /// <returns>数据库上下文</returns>
    private static FurionIdentityDbContext CreateContext(string databasePath, IInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .AddInterceptors(interceptor)
            .Options;
        return new FurionIdentityDbContext(options);
    }

    /// <summary>
    /// 不执行吊销的令牌吊销器
    /// </summary>
    private sealed class NoopRevoker : IFurionTokenRevoker
    {
        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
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
}
