// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域迁移结构与模型一致性测试
/// </summary>
/// <remarks>
/// 结构校验必须基于迁移建出的库，索引与列都要与模型一致。
/// </remarks>
public sealed class FurionIdentityMigrationSchemaTests
{
    /// <summary>
    /// 验证 Users 表索引与模型定义一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Migrate_UsersIndexes_MatchModel(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.MigrateAsync(cancellationToken);

        var modelIndexes = db.Model.FindEntityType(typeof(FurionIdentityUser))!.GetIndexes()
            .Select(index => index.GetDatabaseName())
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var databaseIndexes = await ReadIndexNamesAsync(connection, "Users", cancellationToken);

        await Assert.That(databaseIndexes).IsEquivalentTo(modelIndexes, CollectionOrdering.Matching)
            .Because("a migration-created index that the model does not declare is schema drift.");
    }

    /// <summary>
    /// 验证 Users 表列与模型定义一致
    /// </summary>
    /// <remarks>
    /// 模型属性新增而迁移漏建列时，查询期才报 <c>no such column</c>。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Migrate_UsersColumns_MatchModel(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.MigrateAsync(cancellationToken);

        var modelColumns = db.Model.FindEntityType(typeof(FurionIdentityUser))!.GetProperties()
            .Select(property => property.GetColumnName())
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var databaseColumns = await ReadColumnNamesAsync(connection, "Users", cancellationToken);

        await Assert.That(databaseColumns).IsEquivalentTo(modelColumns, CollectionOrdering.Matching)
            .Because("a migration-created Users table must carry every column the model maps.");
    }

    /// <summary>
    /// 读取表的列名
    /// </summary>
    /// <param name="connection">SQLite 连接</param>
    /// <param name="table">表名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按名称排序的列名清单</returns>
    private static async Task<string[]> ReadColumnNamesAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{table}');";
        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(1));
        }

        return [.. names.OrderBy(name => name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// 读取表的索引名，忽略 SQLite 自动索引
    /// </summary>
    /// <param name="connection">SQLite 连接</param>
    /// <param name="table">表名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按名称排序的索引名清单</returns>
    private static async Task<string[]> ReadIndexNamesAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA index_list('{table}');";
        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var name = reader.GetString(1);
            if (!name.StartsWith("sqlite_autoindex_", StringComparison.Ordinal))
            {
                names.Add(name);
            }
        }

        return [.. names.OrderBy(name => name, StringComparer.Ordinal)];
    }
}
