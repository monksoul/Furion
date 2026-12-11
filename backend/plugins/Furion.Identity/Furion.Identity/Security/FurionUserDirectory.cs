// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Identity.Security;

/// <summary>
/// 用户与角色目录实现
/// </summary>
/// <remarks>
/// 查询结果不含口令。
/// 有租户上下文时，用户列表与详情只返回本租户用户。
/// 有租户上下文时，租户参数必须与当前租户一致。
/// </remarks>
internal sealed class FurionUserDirectory : IFurionUserDirectory, IFurionUserDirectoryAdministration
{
    /// <summary>
    /// 单次分配允许的最大角色数
    /// </summary>
    private const int MaxRolesPerAssignment = 64;

    /// <summary>
    /// 数据库上下文工厂
    /// </summary>
    private readonly IDbContextFactory<FurionIdentityDbContext> _factory;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 租户上下文，空时不做租户限制
    /// </summary>
    private readonly IFurionTenant? _tenant;

    /// <summary>
    /// 作用域工厂，空时不写审计
    /// </summary>
    private readonly IServiceScopeFactory? _scopeFactory;

    /// <summary>
    /// 请求上下文访问器，空时不校验调用者权限
    /// </summary>
    private readonly IHttpContextAccessor? _httpContextAccessor;

    /// <summary>
    /// 创建用户角色目录
    /// </summary>
    /// <param name="factory">数据库上下文工厂</param>
    /// <param name="timeProvider">时钟，默认空时用系统时钟</param>
    /// <param name="tenant">租户上下文，默认空时不做租户限制</param>
    /// <param name="scopeFactory">作用域工厂，默认空时不写审计</param>
    /// <param name="httpContextAccessor">请求上下文访问器，默认空时不校验调用者权限</param>
    /// <exception cref="ArgumentNullException">数据库上下文工厂为空时抛出</exception>
    public FurionUserDirectory(IDbContextFactory<FurionIdentityDbContext> factory, TimeProvider? timeProvider = null, IFurionTenant? tenant = null, IServiceScopeFactory? scopeFactory = null, IHttpContextAccessor? httpContextAccessor = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _tenant = tenant;
        _scopeFactory = scopeFactory;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// 当前租户标识
    /// </summary>
    private string? AmbientTenantId => _tenant?.TenantId;

    /// <inheritdoc />
    /// <remarks>
    /// 当前租户存在时只返回本租户用户。
    /// </remarks>
    public async Task<IReadOnlyList<FurionUserDirectoryRow>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrEmpty(AmbientTenantId))
        {
            query = query.Where(user => user.TenantId == AmbientTenantId);
        }

        var users = await query.OrderBy(user => user.Id)
            .Select(user => new { user.Id, user.Username, user.DisplayName, user.Email, user.IsEnabled, user.CreatedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return users.Select(user => new FurionUserDirectoryRow(user.Id, user.Username, user.DisplayName, user.Email, user.IsEnabled, DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc))).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionRoleDirectoryRow>> GetRolesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var roles = await db.Roles.AsNoTracking().OrderBy(role => role.Id)
            .Select(role => new
            {
                role.Id,
                role.Name,
                role.Description,
                UserCount = db.UserRoles.Count(link => link.RoleId == role.Id),
                PermissionCount = db.RolePermissions.Count(link => link.RoleId == role.Id),
                role.CreatedAt
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return roles.Select(role => new FurionRoleDirectoryRow(role.Id, role.Name, role.Description, role.UserCount, role.PermissionCount, DateTime.SpecifyKind(role.CreatedAt, DateTimeKind.Utc))).ToList();
    }

    /// <inheritdoc />
    /// <remarks>
    /// 当前租户存在时，不属于本租户的用户按查不到处理。
    /// </remarks>
    public async Task<FurionUserDirectoryRow?> FindUserAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken).ConfigureAwait(false);
        if (user is null || (!string.IsNullOrEmpty(AmbientTenantId) && !string.Equals(user.TenantId, AmbientTenantId, StringComparison.Ordinal)))
        {
            return null;
        }

        return new FurionUserDirectoryRow(user.Id, user.Username, user.DisplayName, user.Email, user.IsEnabled, DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionUserRoleRow>> GetUserRolesAsync(int userId, string? tenantId, CancellationToken cancellationToken = default)
    {
        EnsureTenantMatch(tenantId);
        var scope = tenantId ?? string.Empty;
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        await EnsureUserInTenantAsync(db, userId, cancellationToken).ConfigureAwait(false);
        var query = from link in db.UserRoles.AsNoTracking()
                    where link.UserId == userId && (link.TenantId == string.Empty || link.TenantId == scope)
                    join role in db.Roles.AsNoTracking() on link.RoleId equals role.Id
                    orderby link.RoleId
                    select new FurionUserRoleRow(link.UserId, link.RoleId, role.Name);
        var rows = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.DistinctBy(row => row.RoleId).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionUserRoleRow>> GetAllUserRolesAsync(int userId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        await EnsureUserInTenantAsync(db, userId, cancellationToken).ConfigureAwait(false);
        var query = from link in db.UserRoles.AsNoTracking()
                    where link.UserId == userId
                    join role in db.Roles.AsNoTracking() on link.RoleId equals role.Id
                    orderby link.RoleId
                    select new FurionUserRoleRow(link.UserId, link.RoleId, role.Name);
        var rows = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.DistinctBy(row => row.RoleId).ToList();
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色标识清单为空时抛出</exception>
    /// <exception cref="FurionIdentityException">角色清单超限、含未登记角色或越权时抛出</exception>
    public async Task<bool> AssignUserRolesAsync(int userId, string? tenantId, IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        EnsureTenantMatch(tenantId);
        if (roleIds.Count > MaxRolesPerAssignment)
        {
            throw FurionIdentityException.UserRolesInvalid();
        }

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        if (!await db.Users.AnyAsync(user => user.Id == userId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await EnsureUserInTenantAsync(db, userId, cancellationToken).ConfigureAwait(false);
        var validRoles = await db.Roles.AsNoTracking()
            .Where(role => roleIds.Contains(role.Id))
            .Select(role => new { role.Id, role.Name })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (validRoles.Count != roleIds.Distinct().Count())
        {
            throw FurionIdentityException.UserRolesInvalid();
        }

        if (!string.IsNullOrEmpty(tenantId) && validRoles.Any(role => string.Equals(role.Name, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase)))
        {
            throw FurionIdentityException.RoleHostDomainRequired();
        }

        if (_httpContextAccessor?.HttpContext is { } httpContext)
        {
            if (httpContext.User.Identity?.IsAuthenticated != true)
            {
                throw FurionIdentityException.RoleAssignmentEscalation();
            }

            var grantedRoleIds = validRoles.Select(role => role.Id).ToArray();
            var grantedPermissions = await db.RolePermissions.AsNoTracking()
                .Where(link => grantedRoleIds.Contains(link.RoleId))
                .Select(link => link.Permission)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            FurionIdentityEscalationGuard.EnsurePermissionsGrantable(httpContext.User, grantedPermissions);
        }

        using var auditScope = _scopeFactory?.CreateScope();
        var audit = auditScope?.ServiceProvider.GetService<IFurionAuthAuditStore>();
        await FurionIdentityUserRoleWriter.ReplaceAsync(db, userId, tenantId, validRoles.Select(role => role.Id).ToArray(), _timeProvider, audit, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// 校验请求租户与当前租户一致
    /// </summary>
    /// <param name="tenantId">请求操作的租户标识</param>
    /// <exception cref="FurionIdentityException">请求租户与当前租户不一致时抛出</exception>
    private void EnsureTenantMatch(string? tenantId)
    {
        var ambient = AmbientTenantId;
        if (!string.IsNullOrEmpty(ambient) && !string.Equals(ambient, tenantId, StringComparison.Ordinal))
        {
            throw FurionIdentityException.TenantForbidden();
        }
    }

    /// <summary>
    /// 校验目标用户属于当前租户或为全局用户
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="userId">目标用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">目标用户属于其他租户时抛出</exception>
    private async Task EnsureUserInTenantAsync(FurionIdentityDbContext db, int userId, CancellationToken cancellationToken)
    {
        var ambient = AmbientTenantId;
        if (string.IsNullOrEmpty(ambient))
        {
            return;
        }

        var targetTenant = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.TenantId)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(targetTenant) && !string.Equals(targetTenant, ambient, StringComparison.Ordinal))
        {
            throw FurionIdentityException.TenantForbidden();
        }
    }
}
