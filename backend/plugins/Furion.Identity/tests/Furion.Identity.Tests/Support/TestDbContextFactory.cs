// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Tests.Support;

/// <summary>
/// 测试用数据库上下文工厂
/// </summary>
/// <remarks>
/// 按固定选项创建短生命周期上下文，供单例目录类在测试中使用。
/// 选项由用例的内存或临时数据库提供。
/// </remarks>
/// <param name="options">数据库上下文选项</param>
public sealed class TestDbContextFactory(DbContextOptions<FurionIdentityDbContext> options) : IDbContextFactory<FurionIdentityDbContext>
{
    /// <inheritdoc />
    public FurionIdentityDbContext CreateDbContext() => new(options);

    /// <inheritdoc />
    public Task<FurionIdentityDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new FurionIdentityDbContext(options));
}
