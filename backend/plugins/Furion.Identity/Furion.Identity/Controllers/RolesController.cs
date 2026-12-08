// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Mvc;
using Furion.Plugins.Scanning;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace Furion.Identity.Controllers;

/// <summary>
/// 角色管理与权限分配控制器
/// </summary>
/// <remarks>
/// 查看需要 <c>roles.view</c> 权限，改动需要 <c>roles.manage</c> 权限。
/// 写操作只允许宿主域，租户内请求返回 403。
/// </remarks>
/// <param name="roleManager">原生角色管理器</param>
/// <param name="permissions">角色权限码服务</param>
/// <param name="reader">角色管理面只读查询</param>
/// <param name="scanner">插件扫描器</param>
/// <param name="revoker">令牌吊销服务</param>
/// <param name="tenant">当前租户</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="db">身份域数据库上下文</param>
/// <param name="audit">登录审计存储，默认空时不写管理审计</param>
/// <param name="timeProvider">时钟，默认空时用系统时钟</param>
/// <param name="logger">日志记录器，默认空时不记录审计失败</param>
[FurionController]
[Route("roles")]
[FurionPermission(FurionIdentityPermissions.ViewRoles, "View roles")]
public sealed class RolesController(
    RoleManager<FurionIdentityRole> roleManager,
    FurionIdentityRolePermissionService permissions,
    FurionIdentityRoleReader reader,
    IFurionPluginTypeScanner scanner,
    IFurionTokenRevoker revoker,
    IFurionTenant tenant,
    IHttpContextAccessor httpContextAccessor,
    FurionIdentityDbContext db,
    IFurionAuthAuditStore? audit = null,
    TimeProvider? timeProvider = null,
    ILogger<RolesController>? logger = null)
{
    /// <summary>
    /// 单页最大行数
    /// </summary>
    private const int MaxPageSize = 100;

    /// <summary>
    /// 角色是全局资源，写操作只允许宿主域管理员
    /// </summary>
    /// <exception cref="FurionIdentityException">当前请求属于某个租户时抛出</exception>
    private void RequireHostDomain()
    {
        if (!string.IsNullOrEmpty(tenant.TenantId))
        {
            throw FurionIdentityException.RoleHostDomainRequired();
        }
    }

    /// <summary>
    /// 角色分页列表
    /// </summary>
    /// <param name="page">页码，从 1 开始，默认 1</param>
    /// <param name="pageSize">每页行数，默认 20，最大 100</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>一页角色数据和总数</returns>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var result = await reader.ListAsync(page, pageSize, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(new FurionIdentityPage<FurionRoleDirectoryRow>(result.Items, result.Total, page, pageSize));
    }

    /// <summary>
    /// 创建角色
    /// </summary>
    /// <param name="request">创建请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新角色标识</returns>
    /// <exception cref="FurionIdentityException">角色名已存在或为内置角色名时抛出</exception>
    [HttpPost]
    [FurionPermission(FurionIdentityPermissions.ManageRoles, "Manage roles")]
    public async Task<IActionResult> Create([FromBody] CreateRoleRequest request, CancellationToken cancellationToken)
    {
        RequireHostDomain();
        if (string.Equals(request.Name, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase))
        {
            throw FurionIdentityException.RoleProtected();
        }

        var role = new FurionIdentityRole { Name = request.Name, Description = request.Description };
        var result = await roleManager.CreateAsync(role).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw MapRoleFailure(result, request.Name);
        }

        await RecordAuditAsync("role.create", role.Id, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(role.Id);
    }

    /// <summary>
    /// 更新角色
    /// </summary>
    /// <remarks>
    /// 角色改名后吊销全部成员的令牌。
    /// </remarks>
    /// <param name="id">角色标识</param>
    /// <param name="request">更新请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，角色不存在返回 404</returns>
    /// <exception cref="FurionIdentityException">角色为内置管理员或新角色名已存在时抛出</exception>
    [HttpPut("{id:int}")]
    [FurionPermission(FurionIdentityPermissions.ManageRoles, "Manage roles")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateRoleRequest request, CancellationToken cancellationToken)
    {
        RequireHostDomain();
        var existing = await reader.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return new NotFoundResult();
        }

        if (string.Equals(existing.Name, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase) || string.Equals(request.Name, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase))
        {
            throw FurionIdentityException.RoleProtected();
        }

        await EnsureCallerCanManageRoleAsync(id, cancellationToken).ConfigureAwait(false);

        var role = await roleManager.FindByIdAsync(id.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
        if (role is null)
        {
            return new NotFoundResult();
        }

        var renamed = !string.Equals(role.Name, request.Name, StringComparison.Ordinal);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        role.Name = request.Name;
        role.Description = request.Description;
        var result = await roleManager.UpdateAsync(role).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw MapRoleFailure(result, request.Name);
        }

        if (renamed)
        {
            await RevokeRoleMembersAsync(id, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync("role.update", id, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 删除角色，内置角色受保护
    /// </summary>
    /// <remarks>
    /// 删除角色时一并清理用户角色关联与角色权限关联。
    /// 受影响成员的令牌在删除后吊销。
    /// </remarks>
    /// <param name="id">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，角色不存在返回 404</returns>
    /// <exception cref="FurionIdentityException">角色为内置管理员时抛出</exception>
    [HttpDelete("{id:int}")]
    [FurionPermission(FurionIdentityPermissions.ManageRoles, "Manage roles")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        RequireHostDomain();
        var existing = await reader.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return new NotFoundResult();
        }

        if (string.Equals(existing.Name, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase))
        {
            throw FurionIdentityException.RoleProtected();
        }

        await EnsureCallerCanManageRoleAsync(id, cancellationToken).ConfigureAwait(false);

        var affected = await reader.GetMemberIdsAsync(id, cancellationToken).ConfigureAwait(false);
        var role = await roleManager.FindByIdAsync(id.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
        if (role is null)
        {
            return new NotFoundResult();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var result = await roleManager.DeleteAsync(role).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw MapRoleFailure(result, existing.Name);
        }

        await RevokeUsersAsync(affected, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync("role.delete", id, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 全部可用权限目录
    /// </summary>
    /// <returns>权限定义清单</returns>
    [HttpGet("permissions")]
    public IActionResult ListPermissions() => new OkObjectResult(FurionPermissionCatalog.Build(scanner));

    /// <summary>
    /// 角色已分配权限
    /// </summary>
    /// <param name="id">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>权限标识数组，不存在返回 404</returns>
    [HttpGet("{id:int}/permissions")]
    public async Task<IActionResult> GetPermissions(int id, CancellationToken cancellationToken)
    {
        var assigned = await permissions.GetPermissionsAsync(id, cancellationToken).ConfigureAwait(false);
        return assigned is null ? new NotFoundResult() : new OkObjectResult(assigned);
    }

    /// <summary>
    /// 全量替换角色权限，内置管理员受保护
    /// </summary>
    /// <remarks>
    /// 内置角色的权限受保护，修改返回 403。
    /// 替换成功后吊销全部成员的令牌。
    /// </remarks>
    /// <param name="id">角色标识</param>
    /// <param name="request">权限替换请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，角色不存在返回 404</returns>
    /// <exception cref="FurionIdentityException">权限标识未登记或超出调用者权限时抛出</exception>
    [HttpPut("{id:int}/permissions")]
    [FurionPermission(FurionIdentityPermissions.ManageRoles, "Manage roles")]
    public async Task<IActionResult> SetPermissions(int id, [FromBody] SetRolePermissionsRequest request, CancellationToken cancellationToken)
    {
        RequireHostDomain();
        var role = await reader.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return new NotFoundResult();
        }

        if (string.Equals(role.Name, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase))
        {
            throw FurionIdentityException.RolePermissionsProtected();
        }

        await EnsureCallerCanManageRoleAsync(id, cancellationToken).ConfigureAwait(false);

        var requested = (request.Permissions ?? []).Distinct(StringComparer.Ordinal).ToArray();
        if (requested.Any(static permission => string.IsNullOrWhiteSpace(permission) || permission.Length > 128))
        {
            throw FurionIdentityException.RolePermissionInvalid();
        }

        var declared = FurionPermissionCatalog.Build(scanner).Select(static entry => entry.Permission).ToHashSet(StringComparer.Ordinal);
        if (requested.Any(permission => !declared.Contains(permission)))
        {
            throw FurionIdentityException.RolePermissionInvalid();
        }

        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext?.User.Identity?.IsAuthenticated == true)
        {
            if (requested.Any(permission => !FurionPermissionMatcher.Grants(httpContext.User, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
            {
                throw FurionIdentityException.RoleAssignmentEscalation();
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (!await permissions.ReplaceAsync(id, requested, cancellationToken).ConfigureAwait(false))
        {
            return new NotFoundResult();
        }

        await RevokeRoleMembersAsync(id, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await RecordAuditAsync("role.set-permissions", id, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 把角色写入失败转成业务异常
    /// </summary>
    /// <remarks>
    /// 存储写入失败按存储写入异常抛出。
    /// 角色名重复与其他校验失败按角色名冲突抛出。
    /// </remarks>
    /// <param name="result">原生角色管理结果</param>
    /// <param name="roleName">请求里的角色名</param>
    /// <returns>身份域业务异常</returns>
    private static FurionIdentityException MapRoleFailure(IdentityResult result, string roleName)
    {
        return result.Errors.Any(static error => error.Code == "role.store_write_failed") ? FurionIdentityException.RoleStoreWriteFailed(string.Join("; ", result.Errors.Select(static error => error.Description))) : FurionIdentityException.RoleNameConflict(roleName);
    }

    /// <summary>
    /// 校验调用者能管理目标角色
    /// </summary>
    /// <remarks>
    /// 目标角色已分配的权限必须都在调用者权限范围内。
    /// 未认证调用者交给授权管线处理，这里不重复拒绝。
    /// </remarks>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">目标角色权限高于调用者时抛出</exception>
    private async Task EnsureCallerCanManageRoleAsync(int roleId, CancellationToken cancellationToken)
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext?.User.Identity?.IsAuthenticated != true
            || await permissions.GetPermissionsAsync(roleId, cancellationToken).ConfigureAwait(false) is not { } assigned)
        {
            return;
        }

        if (assigned.Any(permission => !FurionPermissionMatcher.Grants(httpContext.User, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }
    }

    /// <summary>
    /// 记录一条角色管理写操作审计
    /// </summary>
    /// <param name="action">动作名</param>
    /// <param name="targetRoleId">目标角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task RecordAuditAsync(string action, int targetRoleId, CancellationToken cancellationToken) =>
        FurionIdentityAdministrationAudit.RecordAsync(
            audit,
            httpContextAccessor.HttpContext,
            tenant,
            timeProvider,
            logger,
            action,
            "role",
            targetRoleId.ToString(CultureInfo.InvariantCulture),
            cancellationToken);

    /// <summary>
    /// 吊销指定角色全部成员的令牌
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RevokeRoleMembersAsync(int roleId, CancellationToken cancellationToken)
    {
        var members = await reader.GetMemberIdsAsync(roleId, cancellationToken).ConfigureAwait(false);
        await RevokeUsersAsync(members, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 吊销一批用户标识的令牌
    /// </summary>
    /// <param name="userIds">用户标识清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RevokeUsersAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        await revoker.RevokeManyAsync(
            userIds.Select(static userId => userId.ToString(CultureInfo.InvariantCulture)).ToArray(),
            cancellationToken).ConfigureAwait(false);
    }
}
