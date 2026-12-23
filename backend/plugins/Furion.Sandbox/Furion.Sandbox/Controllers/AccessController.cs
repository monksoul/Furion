// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 访问管理面控制器
/// </summary>
/// <remarks>
/// 用户与角色读写经 <see cref="IFurionAccessAdministration" /> 交给提供方插件，控制台不识别具体插件。
/// 没有插件提供访问管理面时读写返回 503 空响应体，状态端点仍返回 200。
/// 权限目录端点只读，来自大脑的权限目录契约。
/// </remarks>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
[FurionController]
[FurionSandboxAudit]
[Route("access")]
[FurionPermission(FurionSandboxPermissions.ViewAccess, "View access administration")]
public sealed partial class AccessController(IHttpContextAccessor httpContextAccessor)
{
    /// <summary>
    /// 本次请求的访问管理面提供方
    /// </summary>
    private IFurionAccessAdministration? Provider =>
        httpContextAccessor.HttpContext?.RequestServices?.GetService<IFurionAccessAdministration>();

    /// <summary>
    /// 本次请求的权限目录
    /// </summary>
    private IFurionPermissionCatalog? Catalog =>
        httpContextAccessor.HttpContext?.RequestServices?.GetService<IFurionPermissionCatalog>();

    /// <summary>
    /// 访问管理面状态
    /// </summary>
    /// <returns>提供方是否可用与提供方插件标识</returns>
    [HttpGet]
    public IActionResult Status()
    {
        var provider = Provider;
        return new OkObjectResult(new FurionSandboxAccessStatus(provider is not null, provider?.ProviderPluginId));
    }

    /// <summary>
    /// 全部可用权限目录
    /// </summary>
    /// <remarks>
    /// 目录按完整权限码排序，每条带归属插件标识。
    /// </remarks>
    /// <returns>权限声明清单</returns>
    [HttpGet("permissions")]
    public IActionResult ListPermissions()
    {
        var catalog = Catalog;
        return catalog is null
            ? new StatusCodeResult(StatusCodes.Status503ServiceUnavailable)
            : new OkObjectResult(catalog.List());
    }

    /// <summary>
    /// 用户列表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户清单，没有提供方时返回 503</returns>
    [HttpGet("users")]
    public async Task<IActionResult> ListUsers(CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return new OkObjectResult(await provider.ListUsersAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 用户详情
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户行，用户不存在返回 404</returns>
    [HttpGet("users/{id}")]
    public async Task<IActionResult> ReadUser(string id, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        var user = await provider.FindUserAsync(id, cancellationToken).ConfigureAwait(false);
        return user is null ? new NotFoundResult() : new OkObjectResult(user);
    }

    /// <summary>
    /// 创建用户
    /// </summary>
    /// <param name="request">创建请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新用户标识</returns>
    [HttpPost("users")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> CreateUser([FromBody] FurionUserCreateRequest request, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        var created = await provider.CreateUserAsync(request, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(new FurionSandboxAccessCreated(created));
    }

    /// <summary>
    /// 更新用户
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="request">更新请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    [HttpPut("users/{id}")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> UpdateUser(string id, [FromBody] FurionUserUpdateRequest request, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return await provider.UpdateUserAsync(id, request, cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();
    }

    /// <summary>
    /// 删除用户
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    [HttpDelete("users/{id}")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> DeleteUser(string id, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return await provider.DeleteUserAsync(id, cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();
    }

    /// <summary>
    /// 重置用户口令
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="request">重置口令请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    [HttpPost("users/{id}/password")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> ResetUserPassword(string id, [FromBody] FurionSandboxAccessPasswordRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return Invalid(nameof(request.NewPassword), "The new password must not be empty.");
        }

        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return await provider.ResetUserPasswordAsync(id, request.NewPassword, cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();
    }

    /// <summary>
    /// 用户已分配的角色
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色标识清单，用户不存在返回 404</returns>
    [HttpGet("users/{id}/roles")]
    public async Task<IActionResult> ReadUserRoles(string id, CancellationToken cancellationToken)
    {
        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        var roles = await provider.GetUserRolesAsync(id, cancellationToken).ConfigureAwait(false);
        return roles is null ? new NotFoundResult() : new OkObjectResult(roles);
    }

    /// <summary>
    /// 全量替换用户角色分配
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="request">角色分配请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，用户不存在返回 404</returns>
    [HttpPut("users/{id}/roles")]
    [FurionPermission(FurionSandboxPermissions.ManageAccess, "Manage access administration")]
    public async Task<IActionResult> AssignUserRoles(string id, [FromBody] FurionSandboxAccessRoleIdsRequest request, CancellationToken cancellationToken)
    {
        var roleIds = request.RoleIds ?? [];
        if (roleIds.Any(string.IsNullOrWhiteSpace))
        {
            return Invalid(nameof(request.RoleIds), "Role identifiers must not be empty.");
        }

        if (Provider is not { } provider)
        {
            return Unavailable();
        }

        return await provider.SetUserRolesAsync(id, roleIds, cancellationToken).ConfigureAwait(false)
            ? new NoContentResult()
            : new NotFoundResult();
    }

    /// <summary>
    /// 没有提供方时的响应
    /// </summary>
    /// <returns>503 空响应体</returns>
    private static IActionResult Unavailable() => new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);

    /// <summary>
    /// 请求体字段非法时的响应
    /// </summary>
    /// <param name="field">字段名</param>
    /// <param name="message">拒绝原因，英文</param>
    /// <returns>400 校验问题详情</returns>
    private static IActionResult Invalid(string field, string message) =>
        new BadRequestObjectResult(new ValidationProblemDetails(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [field] = [message]
        })
        {
            Status = StatusCodes.Status400BadRequest
        });
}
