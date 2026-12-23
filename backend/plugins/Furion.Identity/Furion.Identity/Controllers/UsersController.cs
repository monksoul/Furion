// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Mvc;
using Furion.Tenancy;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;

namespace Furion.Identity.Controllers;

/// <summary>
/// 用户管理与角色分配控制器
/// </summary>
/// <remarks>
/// 查看需要 <c>users.view</c> 权限，改动需要 <c>users.manage</c> 权限。
/// 有租户时列表与详情只返回本租户用户。
/// 写操作交给访问管理面，控制器只做参数转换与响应映射。
/// </remarks>
/// <param name="administration">访问管理面</param>
/// <param name="reader">用户管理面只读查询</param>
/// <param name="directory">用户与角色只读目录</param>
/// <param name="tenant">当前租户</param>
[FurionController]
[Route("users")]
[FurionPermission(FurionIdentityPermissions.ViewUsers, "View users")]
public sealed class UsersController(
    IFurionAccessAdministration administration,
    FurionIdentityUserReader reader,
    IFurionUserDirectory directory,
    IFurionTenant tenant)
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
        var id = await administration.CreateUserAsync(
            new FurionUserCreateRequest(request.Username, request.DisplayName, request.Email, request.Password),
            cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(Parse(id));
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
        var updated = await administration.UpdateUserAsync(
            Format(id),
            new FurionUserUpdateRequest(request.DisplayName, request.Email, request.IsEnabled),
            cancellationToken).ConfigureAwait(false);
        return updated ? new NoContentResult() : new NotFoundResult();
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
        => await administration.DeleteUserAsync(Format(id), cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();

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
        var assigned = await administration.SetUserRolesAsync(
            Format(id),
            [.. roleIds.Select(Format)],
            cancellationToken).ConfigureAwait(false);
        return assigned ? new NoContentResult() : new NotFoundResult();
    }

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
        => await administration.ResetUserPasswordAsync(Format(id), request.NewPassword, cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();

    /// <summary>
    /// 把数字标识写成契约用的文本标识
    /// </summary>
    /// <param name="id">数字标识</param>
    /// <returns>文本标识</returns>
    private static string Format(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 把契约返回的文本标识读回数字标识
    /// </summary>
    /// <param name="id">文本标识</param>
    /// <returns>数字标识</returns>
    private static int Parse(string id) => int.Parse(id, CultureInfo.InvariantCulture);
}
