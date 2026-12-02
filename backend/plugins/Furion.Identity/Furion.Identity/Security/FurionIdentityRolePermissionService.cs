// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel;

namespace Furion.Identity.Security;

/// <summary>
/// 角色权限码管理
/// </summary>
/// <remarks>
/// 内部实现类型，不属于插件契约公开面。
/// 权限码按角色维护，替换时自动去重，角色不存在时不写入。
/// 角色实体由原生角色管理器创建、修改与删除。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class FurionIdentityRolePermissionService(FurionIdentityDbContext db)
{
    /// <summary>
    /// 读取角色权限
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>权限码清单，角色不存在时为空</returns>
    public async Task<IReadOnlyList<string>?> GetPermissionsAsync(int roleId, CancellationToken cancellationToken = default)
    {
        if (!await db.Roles.AnyAsync(role => role.Id == roleId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return await db.RolePermissions.AsNoTracking()
            .Where(link => link.RoleId == roleId)
            .OrderBy(link => link.Permission)
            .Select(link => link.Permission)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 全量替换角色权限
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="permissions">权限码清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色存在并替换成功返回真，找不到返回假</returns>
    public async Task<bool> ReplaceAsync(int roleId, IReadOnlyList<string> permissions, CancellationToken cancellationToken = default)
    {
        if (!await db.Roles.AnyAsync(role => role.Id == roleId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var target = permissions.Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var existing = await db.RolePermissions
            .Where(link => link.RoleId == roleId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var removed = existing.Where(link => !target.Contains(link.Permission)).ToList();
        if (removed.Count > 0)
        {
            db.RolePermissions.RemoveRange(removed);
        }

        var existingPermissions = existing.Select(static link => link.Permission).ToHashSet(StringComparer.Ordinal);
        foreach (var permission in target.Where(permission => !existingPermissions.Contains(permission)))
        {
            db.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = roleId, Permission = permission });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
