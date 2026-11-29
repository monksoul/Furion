// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Furion.Identity.Security;

/// <summary>
/// 现有角色表的 Identity 角色存储
/// </summary>
/// <remarks>
/// 只处理角色名与主键，角色权限归插件自己的管理存储。
/// 角色名按不区分大小写匹配，规范化名不写回角色表。
/// 写入失败按 Identity 失败结果返回，不向调用方抛数据库异常。
/// </remarks>
internal sealed class FurionIdentityRoleStore : IRoleStore<FurionIdentityRole>
{
    /// <summary>
    /// 身份数据库上下文
    /// </summary>
    private readonly FurionIdentityDbContext _db;

    /// <summary>
    /// 创建角色存储
    /// </summary>
    /// <param name="db">身份数据库上下文</param>
    /// <exception cref="ArgumentNullException">数据库上下文为空时抛出</exception>
    public FurionIdentityRoleStore(FurionIdentityDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public async Task<IdentityResult> CreateAsync(FurionIdentityRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        _db.Roles.Add(role);
        return await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public async Task<IdentityResult> UpdateAsync(FurionIdentityRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        _db.Roles.Update(role);
        return await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 删除角色时一并清理用户角色关联与角色权限关联。
    /// </remarks>
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public async Task<IdentityResult> DeleteAsync(FurionIdentityRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        var userLinks = await _db.UserRoles
            .Where(link => link.RoleId == role.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var permissionLinks = await _db.RolePermissions
            .Where(link => link.RoleId == role.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        _db.UserRoles.RemoveRange(userLinks);
        _db.RolePermissions.RemoveRange(permissionLinks);
        _db.Roles.Remove(role);
        return await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public Task<string> GetRoleIdAsync(FurionIdentityRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        return Task.FromResult(role.Id.ToString(CultureInfo.InvariantCulture));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public Task<string?> GetRoleNameAsync(FurionIdentityRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        return Task.FromResult<string?>(role.Name);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public Task SetRoleNameAsync(FurionIdentityRole role, string? roleName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        role.Name = roleName ?? string.Empty;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public Task<string?> GetNormalizedRoleNameAsync(FurionIdentityRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        return Task.FromResult<string?>(role.Name.ToUpperInvariant());
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色为空时抛出</exception>
    public Task SetNormalizedRoleNameAsync(FurionIdentityRole role, string? normalizedName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<FurionIdentityRole?> FindByIdAsync(string roleId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(roleId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        return await _db.Roles.FirstOrDefaultAsync(role => role.Id == id, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">角色名为空或只含空白时抛出</exception>
    public async Task<FurionIdentityRole?> FindByNameAsync(string normalizedRoleName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedRoleName);
        var name = normalizedRoleName.ToUpperInvariant();
        return await _db.Roles.FirstOrDefaultAsync(role => role.Name.ToUpper() == name, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>
    /// 保存更改并返回结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功或失败结果</returns>
    private async Task<IdentityResult> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return IdentityResult.Success;
        }
        catch (DbUpdateException)
        {
            return IdentityResult.Failed(new IdentityError
            {
                Code = "role.store_write_failed",
                Description = "The role could not be saved because of a storage conflict; retry the action."
            });
        }
    }
}
