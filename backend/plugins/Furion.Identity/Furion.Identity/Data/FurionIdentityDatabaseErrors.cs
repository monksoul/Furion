// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Data;

/// <summary>
/// 身份域数据库错误识别
/// </summary>
/// <remarks>
/// 只识别唯一约束冲突，其他数据库异常不算冲突。
/// </remarks>
internal static class FurionIdentityDatabaseErrors
{
    /// <summary>
    /// 判断数据库更新异常是否为唯一约束冲突
    /// </summary>
    /// <param name="exception">数据库更新异常</param>
    /// <returns>是唯一约束冲突时为真</returns>
    public static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        if (exception.InnerException is SqliteException sqlite)
        {
            // 错误码 19 表示约束冲突，1555 与 2067 分别是主键与唯一索引冲突
            return sqlite.SqliteErrorCode == 19
                && sqlite.SqliteExtendedErrorCode is 1555 or 2067;
        }

        var message = exception.InnerException?.Message ?? exception.Message;
        return message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)
            || message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase);
    }
}
