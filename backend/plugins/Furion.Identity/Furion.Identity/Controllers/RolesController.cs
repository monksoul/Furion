// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Mvc;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;

namespace Furion.Identity.Controllers;

/// <summary>
/// 角色管理与权限分配控制器
/// </summary>
/// <remarks>
/// 查看需要 <c>roles.view</c> 权限，改动需要 <c>roles.manage</c> 权限。
/// 写操作只允许宿主域，租户内请求返回 403。
/// 写操作交给访问管理面，控制器只做参数转换与响应映射。
/// </remarks>
/// <param name="administration">访问管理面</param>
/// <param name="permissions">角色权限码服务</param>
/// <param name="reader">角色管理面只读查询</param>
/// <param name="catalog">权限目录</param>
[FurionController]
[Route("roles")]
[FurionPermission(FurionIdentityPermissions.ViewRoles, "View roles")]
public sealed class RolesController(
    IFurionAccessAdministration administration,
    FurionIdentityRolePermissionService permissions,
    FurionIdentityRoleReader reader,
    IFurionPermissionCatalog catalog)
{
    /// <summary>
    /// 单页最大行数
    /// </summary>
    private const int MaxPageSize = 100;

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
        var id = await administration.CreateRoleAsync(new FurionRoleCreateRequest(request.Name, request.Description), cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(Parse(id));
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
        var updated = await administration.UpdateRoleAsync(
            Format(id),
            new FurionRoleUpdateRequest(request.Name, request.Description),
            cancellationToken).ConfigureAwait(false);
        return updated ? new NoContentResult() : new NotFoundResult();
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
        => await administration.DeleteRoleAsync(Format(id), cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();

    /// <summary>
    /// 全部可用权限目录
    /// </summary>
    /// <returns>权限定义清单</returns>
    [HttpGet("permissions")]
    public IActionResult ListPermissions() => new OkObjectResult(catalog.List());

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
        var replaced = await administration.SetRolePermissionsAsync(Format(id), request.Permissions ?? [], cancellationToken).ConfigureAwait(false);
        return replaced ? new NoContentResult() : new NotFoundResult();
    }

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
