// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using System.Data.Common;

namespace Furion.Identity.Tests;

/// <summary>
/// 令牌吊销实现的测试
/// </summary>
/// <remarks>
/// 批量吊销必须一次性处理，不按用户逐个执行。
/// 数据库用内存 SQLite，命令计数由拦截器采集。
/// </remarks>
public sealed class FurionIdentityTokenRevokerTests
{
    /// <summary>
    /// 验证批量吊销不按用户逐个执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RevokeMany_CallsBulkPathOnce(CancellationToken cancellationToken)
    {
        var now = new DateTimeOffset(2032, 3, 4, 5, 6, 7, TimeSpan.Zero);
        await using var database = await CreateMemoryDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        for (var id = 1; id <= 3; id++)
        {
            db.Users.Add(new FurionIdentityUser { Id = id, Username = $"u{id}", DisplayName = $"U{id}", PasswordHash = "x" });
            db.RefreshTokens.Add(new FurionIdentityRefreshToken { UserId = id, TokenHash = $"hash-{id}", ExpiresAt = now.UtcDateTime.AddDays(1) });
        }

        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
        var audit = new InMemoryAuthAuditStore();
        var revoker = new FurionIdentityTokenRevoker(db, new FakeTimeProvider(now), audit);

        database.Counter.Reset();
        await revoker.RevokeManyAsync(["1", "2", "3"], cancellationToken);

        await Assert.That(database.Counter.Selects).IsEqualTo(1)
            .Because("the batch path must load the whole user set with one query instead of one query per user.");
        await Assert.That(database.Counter.Updates).IsEqualTo(2)
            .Because("the batch path must run one users update and one refresh-token update, not one pair per user.");

        db.ChangeTracker.Clear();
        await Assert.That(await db.Users.Select(static user => user.TokenVersion).ToListAsync(cancellationToken)).IsEquivalentTo([1, 1, 1], CollectionOrdering.Matching);
        await Assert.That(await db.RefreshTokens.CountAsync(static token => token.RevokedAt != null, cancellationToken)).IsEqualTo(3);
        await Assert.That(await audit.GetRecentAsync(10, cancellationToken)).Count().IsEqualTo(3);
    }

    /// <summary>
    /// 验证吊销后同步跟踪实体的并发令牌，后续保存不误报并发冲突
    /// </summary>
    /// <remarks>
    /// 吊销用原子自增改令牌版本，跟踪实体里的旧版本会让后续整行保存撞并发令牌。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RevokeAll_SynchronizesTrackedConcurrencyToken(CancellationToken cancellationToken)
    {
        var now = new DateTimeOffset(2032, 3, 4, 5, 6, 7, TimeSpan.Zero);
        await using var database = await CreateMemoryDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        db.Users.Add(new FurionIdentityUser { Id = 1, Username = "u1", DisplayName = "U1", PasswordHash = "x" });
        await db.SaveChangesAsync(cancellationToken);

        var revoker = new FurionIdentityTokenRevoker(db, new FakeTimeProvider(now));
        await revoker.RevokeAllAsync("1", cancellationToken);

        var tracked = await db.Users.SingleAsync(user => user.Id == 1, cancellationToken);
        tracked.DisplayName = "Renamed";
        await db.SaveChangesAsync(cancellationToken);

        await Assert.That(tracked.TokenVersion).IsEqualTo(1);
    }

    /// <summary>
    /// 创建带命令计数器的内存数据库
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内存库句柄</returns>
    private static async Task<MemoryDatabase> CreateMemoryDatabaseAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(cancellationToken);
        var counter = new CommandCounter();
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(counter)
            .Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.MigrateAsync(cancellationToken);
        return new MemoryDatabase(connection, options, counter);
    }

    /// <summary>
    /// 内存库句柄
    /// </summary>
    /// <remarks>
    /// 释放时关闭 SQLite 连接。
    /// </remarks>
    /// <param name="Connection">SQLite 内存连接</param>
    /// <param name="Options">上下文选项</param>
    /// <param name="Counter">命令计数器</param>
    private sealed record MemoryDatabase(SqliteConnection Connection, DbContextOptions<FurionIdentityDbContext> Options, CommandCounter Counter) : IAsyncDisposable
    {
        /// <inheritdoc />
        public async ValueTask DisposeAsync() => await Connection.DisposeAsync();
    }

    /// <summary>
    /// 按语句类型计数数据库命令
    /// </summary>
    /// <remarks>
    /// 只区分读与写两类。
    /// 批量路径只做一次读装载与两条批量更新。
    /// </remarks>
    private sealed class CommandCounter : DbCommandInterceptor
    {
        /// <summary>
        /// 读语句条数
        /// </summary>
        private int _selects;

        /// <summary>
        /// 写语句条数
        /// </summary>
        private int _updates;

        /// <summary>
        /// 读语句条数
        /// </summary>
        public int Selects => Volatile.Read(ref _selects);

        /// <summary>
        /// 写语句条数
        /// </summary>
        public int Updates => Volatile.Read(ref _updates);

        /// <summary>
        /// 清零计数
        /// </summary>
        public void Reset()
        {
            Interlocked.Exchange(ref _selects, 0);
            Interlocked.Exchange(ref _updates, 0);
        }

        /// <inheritdoc />
        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Count(command);
            return result;
        }

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Count(command);
            return ValueTask.FromResult(result);
        }

        /// <inheritdoc />
        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            Count(command);
            return result;
        }

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Count(command);
            return ValueTask.FromResult(result);
        }

        /// <summary>
        /// 按语句文本中的关键字计数
        /// </summary>
        /// <param name="command">数据库命令</param>
        private void Count(DbCommand command)
        {
            var text = command.CommandText;
            if (text.Contains("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Increment(ref _selects);
            }
            else if (text.Contains("UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Increment(ref _updates);
            }
        }
    }
}
