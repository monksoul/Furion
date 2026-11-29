// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using System.Data.Common;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域存储查询形状测试
/// </summary>
/// <remarks>
/// 用户名登录查询必须走规范化列的唯一索引，不能再对 Username 套 lower/upper 函数。
/// </remarks>
public sealed class FurionIdentityStoreQueryShapeTests
{
    /// <summary>
    /// 规范化用户名列有唯一索引
    /// </summary>
    [Test]
    public async Task NormalizedUsername_HasUniqueIndex()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        await using var db = new FurionIdentityDbContext(options);
        var entity = db.Model.FindEntityType(typeof(FurionIdentityUser));
        await Assert.That(entity).IsNotNull();

        var index = entity!.GetIndexes().SingleOrDefault(candidate =>
            candidate.Properties.Count == 1
            && candidate.Properties[0].Name == nameof(FurionIdentityUser.NormalizedUsername));

        await Assert.That(index).IsNotNull();
        await Assert.That(index!.IsUnique).IsTrue();
    }

    /// <summary>
    /// 大小写不同的用户名经规范化列命中同一账号，且查询不套大小写函数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserManager_FindsUserWithDifferentCase_WithoutCaseFunctions(CancellationToken cancellationToken)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(cancellationToken);
        var interceptor = new CapturingCommandInterceptor();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions<FurionIdentityOptions>();
        services.AddDbContextFactory<FurionIdentityDbContext>((_, options) => options.UseSqlite(connection).AddInterceptors(interceptor));
        FurionIdentityModule.AddStores(services);
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>();
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<FurionIdentityUser>>();
        var created = await users.CreateAsync(new FurionIdentityUser { Username = "Alice", DisplayName = "Alice" }, "Passw0rd!");
        await Assert.That(created.Succeeded).IsTrue().Because(string.Join("; ", created.Errors.Select(static error => error.Description)));

        interceptor.Clear();
        var found = await users.FindByNameAsync("alice");

        await Assert.That(found).IsNotNull();
        await Assert.That(found!.Username).IsEqualTo("Alice");
        await Assert.That(interceptor.CommandText).Contains("NormalizedUsername");
        await Assert.That(interceptor.CommandText).DoesNotContain("lower(");
        await Assert.That(interceptor.CommandText).DoesNotContain("upper(");
    }

    /// <summary>
    /// 记录最后一条查询命令文本的拦截器
    /// </summary>
    private sealed class CapturingCommandInterceptor : DbCommandInterceptor
    {
        /// <summary>
        /// 最后一条命令文本
        /// </summary>
        public string CommandText { get; private set; } = string.Empty;

        /// <inheritdoc />
        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            CommandText = command.CommandText;
            return base.ReaderExecuting(command, eventData, result);
        }

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            CommandText = command.CommandText;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        /// <summary>
        /// 清空已记录的命令文本
        /// </summary>
        public void Clear() => CommandText = string.Empty;
    }
}
