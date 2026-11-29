// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 身份域用户停用守卫
/// </summary>
/// <remarks>
/// 同一租户范围只剩一个启用用户时，停用被拒绝。
/// </remarks>
internal static class FurionIdentityUserDisabling
{
    /// <summary>
    /// 构造只命中非最后启用用户的停用查询
    /// </summary>
    /// <param name="scope">同一租户范围的用户查询</param>
    /// <param name="userId">待停用用户标识</param>
    /// <returns>可执行停用的查询</returns>
    public static IQueryable<FurionIdentityUser> Guarded(IQueryable<FurionIdentityUser> scope, int userId)
        => scope
            .Where(candidate => candidate.Id == userId && candidate.IsEnabled)
            .Where(candidate => scope.Count(other => other.IsEnabled) > 1);
}
