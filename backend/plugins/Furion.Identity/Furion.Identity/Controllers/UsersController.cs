// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Mvc;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Controllers;

/// <summary>
/// 用户管理与角色分配控制器
/// </summary>
/// <remarks>
/// 查看需要 <c>users.view</c> 权限，改动需要 <c>users.manage</c> 权限。
/// 有租户时列表与详情只返回本租户用户。
/// </remarks>
/// <param name="accounts">用户账号写入服务</param>
/// <param name="reader">用户管理面只读查询</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="directory">用户与角色只读目录</param>
/// <param name="administration">用户角色分配写面</param>
/// <param name="roles">角色存储</param>
/// <param name="tenant">当前租户</param>
/// <param name="audit">登录审计存储，默认空时不写管理审计</param>
/// <param name="timeProvider">时钟，默认空时用系统时钟</param>
/// <param name="logger">日志记录器，默认空时不记录审计失败</param>
[FurionController]
[Route("users")]
[FurionPermission(FurionIdentityPermissions.ViewUsers, "View users")]
public sealed class UsersController(
    FurionIdentityAccountService accounts,
    FurionIdentityUserReader reader,
    IHttpContextAccessor httpContextAccessor,
    IFurionUserDirectory directory,
    IFurionUserDirectoryAdministration administration,
    IFurionRoleStore roles,
    IFurionTenant tenant,
    IFurionAuthAuditStore? audit = null,
    TimeProvider? timeProvider = null,
    ILogger<UsersController>? logger = null)
{
    /// <summary>
    /// 单页最大行数
    /// </summary>
    private const int MaxPageSize = 100;

    /// <summary>
    /// 当前请求的租户范围，宿主域为空
    /// </summary>
    private string? TenantScope => string.IsNullOrEmpty(tenant.TenantId) ? null : tenant.TenantId;

    /// <summary>
    /// 用户分页列表
    /// </summary>
    /// <param name="page">页码，从 1 开始，默认 1</param>
    /// <param name="pageSize">每页行数，默认 20，最大 100</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>一页用户数据和总数</returns>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var result = await reader.ListAsync(TenantScope, page, pageSize, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(new FurionIdentityPage<FurionUserDirectoryRow>(result.Items, result.Total, page, pageSize));
    }

    /// <summary>
    /// 创建用户
    /// </summary>
    /// <param name="request">创建请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新用户标识</returns>
    /// <exception cref="FurionIdentityException">用户名已存在、口令不合策略或校验失败时抛出</exception>
    [HttpPost]
    [FurionPermission(FurionIdentityPermissions.ManageUsers, "Manage users")]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var id = await accounts.CreateAsync(
            request.Username,
            request.DisplayName,
            request.Email,
            request.Password,
            TenantScope,
            cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync("user.create", id, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(id);
    }

    /// <summary>
    /// 用户详情
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户详情，未找到为 404</returns>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var user = await reader.FindAsync(id, TenantScope, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return new NotFoundResult();
        }

        var assignedRoles = await directory.GetUserRolesAsync(id, tenant.TenantId, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(new UserDetailResponse(user.Id, user.Username, user.DisplayName, user.Email, user.IsEnabled, assignedRoles.ToArray()));
    }

    /// <summary>
    /// 更新用户
    /// </summary>
    /// <remarks>
    /// 停用后吊销目标用户全部令牌。
    /// </remarks>
    /// <param name="id">用户标识</param>
    /// <param name="request">更新请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    /// <exception cref="FurionIdentityException">权限越界、禁用自己或最后一个启用账号时抛出</exception>
    [HttpPut("{id:int}")]
    [FurionPermission(FurionIdentityPermissions.ManageUsers, "Manage users")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var existing = await reader.FindAsync(id, TenantScope, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return new NotFoundResult();
        }

        await EnsureTargetWithinCallerAsync(id, cancellationToken).ConfigureAwait(false);
        if (!request.IsEnabled && int.TryParse(httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var currentId) && currentId == id)
        {
            throw FurionIdentityException.CannotDisableSelf();
        }

        if (!await accounts.UpdateAsync(id, TenantScope, request.DisplayName, request.Email, request.IsEnabled, cancellationToken).ConfigureAwait(false))
        {
            return new NotFoundResult();
        }

        await RecordAuditAsync("user.update", id, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 删除用户
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    /// <exception cref="FurionIdentityException">删除自己或目标权限越界时抛出</exception>
    [HttpDelete("{id:int}")]
    [FurionPermission(FurionIdentityPermissions.ManageUsers, "Manage users")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await EnsureTargetWithinCallerAsync(id, cancellationToken).ConfigureAwait(false);
        if (int.TryParse(httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var currentId) && currentId == id)
        {
            throw FurionIdentityException.CannotDeleteSelf();
        }

        if (!await accounts.DeleteAsync(id, TenantScope, cancellationToken).ConfigureAwait(false))
        {
            return new NotFoundResult();
        }

        await RecordAuditAsync("user.delete", id, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 列出用户在请求租户下的有效角色
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户角色关联行，用户不存在为 404</returns>
    [HttpGet("{id:int}/roles")]
    public async Task<IActionResult> GetRoles(int id, CancellationToken cancellationToken)
    {
        if (!await reader.IsRoleAssignableAsync(id, TenantScope, cancellationToken).ConfigureAwait(false))
        {
            return new NotFoundResult();
        }

        var assigned = await directory.GetUserRolesAsync(id, tenant.TenantId, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(assigned);
    }

    /// <summary>
    /// 全量替换用户角色分配
    /// </summary>
    /// <remarks>
    /// 租户内不允许分配内置管理员角色。
    /// 分配成功后目标用户全部令牌立即失效。
    /// </remarks>
    /// <param name="id">用户标识</param>
    /// <param name="roleIds">角色标识数组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    /// <exception cref="ArgumentNullException">角色标识数组为空时抛出</exception>
    /// <exception cref="FurionException">角色标识非法、超过 64 项或权限越界时抛出</exception>
    [HttpPut("{id:int}/roles")]
    [FurionPermission(FurionIdentityPermissions.ManageUsers, "Manage users")]
    public async Task<IActionResult> AssignRoles(int id, [FromBody] int[] roleIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        if (!await reader.IsRoleAssignableAsync(id, TenantScope, cancellationToken).ConfigureAwait(false))
        {
            return new NotFoundResult();
        }

        await EnsureTargetWithinCallerAsync(id, cancellationToken).ConfigureAwait(false);
        await EnsureRoleAssignmentAllowedAsync(roleIds, cancellationToken).ConfigureAwait(false);
        var assigned = await administration.AssignUserRolesAsync(id, tenant.TenantId, roleIds, cancellationToken).ConfigureAwait(false);
        if (!assigned)
        {
            return new NotFoundResult();
        }

        await RecordAuditAsync("user.assign-roles", id, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 记录一条用户管理写操作审计
    /// </summary>
    /// <param name="action">动作名</param>
    /// <param name="targetUserId">目标用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task RecordAuditAsync(string action, int targetUserId, CancellationToken cancellationToken) =>
        FurionIdentityAdministrationAudit.RecordAsync(
            audit,
            httpContextAccessor.HttpContext,
            tenant,
            timeProvider,
            logger,
            action,
            "user",
            targetUserId.ToString(CultureInfo.InvariantCulture),
            cancellationToken);

    /// <summary>
    /// 管理员重置用户口令
    /// </summary>
    /// <remarks>
    /// 重置成功后吊销目标用户全部令牌。
    /// </remarks>
    /// <param name="id">用户标识</param>
    /// <param name="request">重置口令请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    /// <exception cref="FurionIdentityException">新口令不合策略、写入冲突或目标权限越界时抛出</exception>
    [HttpPost("{id:int}/reset-password")]
    [FurionPermission(FurionIdentityPermissions.ManageUsers, "Manage users")]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        await EnsureTargetWithinCallerAsync(id, cancellationToken).ConfigureAwait(false);
        if (!await accounts.ResetPasswordAsync(id, TenantScope, request.NewPassword, cancellationToken).ConfigureAwait(false))
        {
            return new NotFoundResult();
        }

        await RecordAuditAsync("user.reset-password", id, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 要求目标用户的权限不超过调用者当前权限
    /// </summary>
    /// <remarks>
    /// 无请求上下文时失败关闭。
    /// 未认证按零权限比较，目标带任何权限即拒绝。
    /// 持有通配或父级 <c>manage</c> 权限时视为持有。
    /// </remarks>
    /// <param name="id">目标用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">目标用户权限超出调用者权限或取不到请求上下文时抛出</exception>
    private async Task EnsureTargetWithinCallerAsync(int id, CancellationToken cancellationToken)
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext is null)
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }

        var targetRoles = await directory.GetAllUserRolesAsync(id, cancellationToken).ConfigureAwait(false);
        var granted = await roles.GetPermissionsForRoleIdsAsync(targetRoles.Select(static row => row.RoleId).ToArray(), cancellationToken).ConfigureAwait(false);
        if (granted.Any(permission => !FurionPermissionMatcher.Grants(httpContext.User, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }
    }

    /// <summary>
    /// 校验待分配角色的权限不超过调用者
    /// </summary>
    /// <remarks>
    /// 无请求上下文或未认证时失败关闭。
    /// </remarks>
    /// <param name="roleIds">待分配角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">角色权限超出调用者权限或取不到已认证调用方时抛出</exception>
    private async Task EnsureRoleAssignmentAllowedAsync(IReadOnlyList<int> roleIds, CancellationToken cancellationToken)
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext?.User.Identity?.IsAuthenticated != true)
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }

        var granted = await roles.GetPermissionsForRoleIdsAsync(roleIds, cancellationToken).ConfigureAwait(false);
        if (granted.Any(permission => !FurionPermissionMatcher.Grants(httpContext.User, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }
    }
}
