// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Furion.Identity.Tests;

/// <summary>
/// 用户写入的并发冲突处理
/// </summary>
/// <remarks>
/// 用户表的令牌版本与启用状态是并发令牌，两个操作同时改一行时只有一个能成功。
/// 失败的一方必须拿到身份域冲突异常，而不是把数据库异常漏成 500。
/// 用临时文件库，让两个上下文真的看到同一份数据。
/// </remarks>
public sealed class FurionIdentityConcurrencyTests
{
    /// <summary>
    /// 并发写同一用户时翻译成身份域冲突异常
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
    /// 用真实原生用户管理器组装账号服务
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <returns>账号服务</returns>
    private static FurionIdentityAccountService CreateAccountService(FurionIdentityDbContext db)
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
        return new FurionIdentityAccountService(userManager, db, new NoopRevoker());
    }

    /// <summary>
    /// 创建指向同一个库文件的上下文并完成迁移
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
    /// 不执行吊销的令牌吊销器
    /// </summary>
    private sealed class NoopRevoker : IFurionTokenRevoker
    {
        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
