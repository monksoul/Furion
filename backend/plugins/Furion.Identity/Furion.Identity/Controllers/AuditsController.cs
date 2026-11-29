// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Identity.Controllers;

/// <summary>
/// 登录审计查询控制器
/// </summary>
/// <remarks>
/// 需要 <c>audits.view</c> 权限。
/// 有租户时只返回当前租户的记录。
/// </remarks>
/// <param name="store">登录审计存储</param>
/// <param name="tenant">当前租户</param>
[FurionController]
[Route("audits")]
[FurionPermission(FurionIdentityPermissions.ViewAudits, "View authentication audits")]
public sealed class AuditsController(IFurionAuthAuditStore store, IFurionTenant tenant)
{
    /// <summary>
    /// 单次最大返回行数
    /// </summary>
    private const int MaxTake = 200;

    /// <summary>
    /// 查询最近的登录审计记录
    /// </summary>
    /// <param name="take">最大返回行数，默认 50，最大 200</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按发生时刻倒序的审计条目</returns>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int take = 50, CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, MaxTake);
        var tenantId = tenant.TenantId;

        var items = string.IsNullOrEmpty(tenantId)
            ? await store.GetRecentAsync(take, cancellationToken).ConfigureAwait(false)
            : (await store.GetRecentAsync(MaxTake, tenantId, cancellationToken).ConfigureAwait(false))
                .Where(entry => string.Equals(entry.TenantId, tenantId, StringComparison.Ordinal))
                .Take(take)
                .ToArray();

        return new OkObjectResult(items);
    }
}
