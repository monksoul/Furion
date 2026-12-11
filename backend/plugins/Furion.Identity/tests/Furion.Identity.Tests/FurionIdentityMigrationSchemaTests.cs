// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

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
    /// 验证迁移建出的全部表列与索引和模型一致
    /// </summary>
    /// <remarks>
    /// 模型、迁移与快照三者漂移时，只校验 Users 表会漏掉其他实体。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Migrate_AllTables_ColumnsAndIndexes_MatchModel(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.MigrateAsync(cancellationToken);

        var tables = db.Model.GetEntityTypes()
            .Select(static entity => new
            {
                Table = entity.GetTableName(),
                Columns = entity.GetProperties()
                    .Select(static property => property.GetColumnName())
                    .OrderBy(static name => name, StringComparer.Ordinal)
                    .ToArray(),
                Indexes = entity.GetIndexes()
                    .Select(static index => index.GetDatabaseName())
                    .Where(static name => !string.IsNullOrEmpty(name))
                    .OrderBy(static name => name, StringComparer.Ordinal)
                    .ToArray(),
                RequiredColumns = entity.GetProperties()
                    .Where(static property => !property.IsPrimaryKey() && !property.IsNullable)
                    .Select(static property => property.GetColumnName())
                    .OrderBy(static name => name, StringComparer.Ordinal)
                    .ToArray(),
                PrimaryKeyColumns = entity.GetProperties()
                    .Where(static property => property.IsPrimaryKey())
                    .Select(static property => property.GetColumnName())
                    .ToArray()
            })
            .Where(static entity => !string.IsNullOrEmpty(entity.Table))
            .ToArray();

        foreach (var table in tables)
        {
            var databaseColumns = await ReadColumnNamesAsync(connection, table.Table!, cancellationToken);
            var databaseIndexes = await ReadIndexNamesAsync(connection, table.Table!, cancellationToken);
            var databaseNullability = await ReadColumnNullabilityAsync(connection, table.Table!, cancellationToken);

            await Assert.That(databaseColumns).IsEquivalentTo(table.Columns, CollectionOrdering.Matching)
                .Because($"every migrated column of table '{table.Table}' must match the model.");
            await Assert.That(databaseIndexes).IsEquivalentTo(table.Indexes, CollectionOrdering.Matching)
                .Because($"every migrated index of table '{table.Table}' must match the model.");
            foreach (var column in table.Columns)
            {
                if (table.PrimaryKeyColumns.Contains(column, StringComparer.Ordinal))
                {
                    continue;
                }

                var expectedNullable = !table.RequiredColumns.Contains(column, StringComparer.Ordinal);
                await Assert.That(databaseNullability[column]).IsEqualTo(expectedNullable)
                    .Because($"column '{table.Table}.{column}' nullability must match the model.");
            }
        }
    }

    /// <summary>
    /// 验证模型快照与当前模型一致
    /// </summary>
    /// <remarks>
    /// 快照落后于模型时，下一次迁移会从旧基线生成，产生漏列或重复列。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ModelSnapshot_MatchesCurrentModel(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new FurionIdentityDbContext(options);
        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        var snapshot = migrationsAssembly.ModelSnapshot;

        await Assert.That(snapshot).IsNotNull().Because("the identity database must ship a model snapshot.");
        var initializer = db.GetService<IModelRuntimeInitializer>();
        var snapshotModel = initializer.Initialize(snapshot!.Model!, designTime: true, validationLogger: null);
        var currentModel = db.GetService<IDesignTimeModel>().Model;
        var differ = db.GetService<IMigrationsModelDiffer>();
        var differences = differ.GetDifferences(snapshotModel.GetRelationalModel(), currentModel.GetRelationalModel());

        await Assert.That(differences).IsEmpty()
            .Because("the model snapshot must match the current model, otherwise the next migration starts from a stale baseline.");
    }

    /// <summary>
    /// 读取表的列可空性
    /// </summary>
    /// <param name="connection">SQLite 连接</param>
    /// <param name="table">表名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>列名到是否可空的映射</returns>
    private static async Task<Dictionary<string, bool>> ReadColumnNullabilityAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{table}');";
        var nullability = new Dictionary<string, bool>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            nullability[reader.GetString(1)] = reader.GetInt32(3) == 0;
        }

        return nullability;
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
