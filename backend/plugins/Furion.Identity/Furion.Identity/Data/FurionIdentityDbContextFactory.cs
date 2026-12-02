// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using System.ComponentModel;

namespace Furion.Identity.Data;

/// <summary>
/// 身份域数据库上下文设计时工厂
/// </summary>
/// <remarks>
/// 内部实现类型，不属于插件契约公开面。
/// 连接串取环境变量 <c>FURION_IDENTITY_DESIGN_CONNECTION</c>。
/// 没有这个环境变量时用临时目录中的 SQLite 文件，脚手架不写库文件。
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class FurionIdentityDbContextFactory : IDesignTimeDbContextFactory<FurionIdentityDbContext>
{
    /// <summary>
    /// 设计时数据库连接串的环境变量名
    /// </summary>
    public const string DesignConnectionEnvironmentVariable = "FURION_IDENTITY_DESIGN_CONNECTION";

    /// <inheritdoc />
    public FurionIdentityDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable(DesignConnectionEnvironmentVariable)
            ?? $"Data Source={Path.Combine(Path.GetTempPath(), "furion-identity-design.db")}";
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
            .UseSqlite(connection)
            .Options;
        return new FurionIdentityDbContext(options);
    }
}
