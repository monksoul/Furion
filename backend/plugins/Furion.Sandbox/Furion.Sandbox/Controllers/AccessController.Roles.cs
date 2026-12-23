// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 访问管理面控制器的角色部分
/// </summary>
public sealed partial class AccessController
{
    /// <summary>
    /// 角色列表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色清单，没有提供方时返回 503</returns>
    [HttpGet("roles")]
    public async Task<IActionResult> ListRoles(CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return new OkObjectResult(await provider.ListRolesAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 创建角色
    /// </summary>
    /// <param name="request">创建请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新角色标识</returns>
    [HttpPost("roles")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> CreateRole([FromBody] FurionRoleCreateRequest request, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        var created = await provider.CreateRoleAsync(request, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(new FurionSandboxAccessCreated(created));
    }

    /// <summary>
    /// 更新角色
    /// </summary>
    /// <param name="id">角色标识</param>
    /// <param name="request">更新请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，角色不存在返回 404</returns>
    [HttpPut("roles/{id}")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> UpdateRole(string id, [FromBody] FurionRoleUpdateRequest request, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return await provider.UpdateRoleAsync(id, request, cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();
    }

    /// <summary>
    /// 删除角色
    /// </summary>
    /// <param name="id">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，角色不存在返回 404</returns>
    [HttpDelete("roles/{id}")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> DeleteRole(string id, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return await provider.DeleteRoleAsync(id, cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();
    }

    /// <summary>
    /// 角色已授予的权限
    /// </summary>
    /// <param name="id">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完整权限码清单，角色不存在返回 404</returns>
    [HttpGet("roles/{id}/permissions")]
    public async Task<IActionResult> ReadRolePermissions(string id, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        var permissions = await provider.GetRolePermissionsAsync(id, cancellationToken).ConfigureAwait(false);
        return permissions is null ? new NotFoundResult() : new OkObjectResult(permissions);
    }

    /// <summary>
    /// 全量替换角色权限
    /// </summary>
    /// <param name="id">角色标识</param>
    /// <param name="request">权限授予请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，角色不存在返回 404</returns>
    [HttpPut("roles/{id}/permissions")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> AssignRolePermissions(string id, [FromBody] FurionSandboxAccessPermissionsRequest request, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return await provider.SetRolePermissionsAsync(id, request.Permissions ?? [], cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();
    }
}
