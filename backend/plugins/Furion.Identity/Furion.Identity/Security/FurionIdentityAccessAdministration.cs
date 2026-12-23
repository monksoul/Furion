// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Tenancy;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Security;

/// <summary>
/// 身份域访问管理面实现
/// </summary>
/// <remarks>
/// 每次调用自建插件作用域，取身份域自己的作用域服务。
/// 写操作按当前请求的租户与调用者权限收口，并落管理审计。
/// 抛出的业务异常带身份插件标识，错误码不随调用方插件变化。
/// </remarks>
/// <param name="scopeFactory">插件作用域工厂</param>
/// <param name="catalog">权限目录</param>
/// <param name="pluginId">身份插件标识</param>
/// <param name="tenant">当前租户，默认空时按宿主域处理</param>
/// <param name="httpContextAccessor">请求上下文访问器，默认空时不校验调用者</param>
/// <param name="logger">日志记录器，默认空时不记录审计失败</param>
/// <param name="timeProvider">时钟，默认空时用系统时钟</param>
internal sealed class FurionIdentityAccessAdministration(
    IServiceScopeFactory scopeFactory,
    IFurionPermissionCatalog catalog,
    string pluginId,
    IFurionTenant? tenant = null,
    IHttpContextAccessor? httpContextAccessor = null,
    ILogger<FurionIdentityAccessAdministration>? logger = null,
    TimeProvider? timeProvider = null) : IFurionAccessAdministration
{
    /// <summary>
    /// 单次角色分配允许的最大角色数
    /// </summary>
    private const int MaxRolesPerAssignment = 64;

    /// <inheritdoc />
    public string ProviderPluginId => pluginId;

    /// <summary>
    /// 当前请求上下文
    /// </summary>
    private HttpContext? CurrentContext => httpContextAccessor?.HttpContext;

    /// <summary>
    /// 当前请求的租户范围，宿主域为空
    /// </summary>
    private string? TenantScope => string.IsNullOrEmpty(tenant?.TenantId) ? null : tenant!.TenantId;

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionUserRow>> ListUsersAsync(CancellationToken cancellationToken = default)
    {
        return await RunAsync(async (services, token) =>
        {
            var reader = services.GetRequiredService<FurionIdentityUserReader>();
            var rows = await reader.ListAllAsync(TenantScope, token).ConfigureAwait(false);
            var protectedIds = await reader.ListProtectedUserIdsAsync(token).ConfigureAwait(false);
            return (IReadOnlyList<FurionUserRow>)[.. rows.Select(row => new FurionUserRow(
                Format(row.Id),
                row.Username,
                row.DisplayName,
                row.Email,
                row.IsEnabled,
                ToUtc(row.CreatedAt),
                protectedIds.Contains(row.Id)))];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<FurionUserRow?> FindUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        RequireId(userId);
        if (!TryParse(userId, out var id))
        {
            return null;
        }

        return await RunAsync(async (services, token) =>
        {
            var reader = services.GetRequiredService<FurionIdentityUserReader>();
            var row = await reader.FindAsync(id, TenantScope, token).ConfigureAwait(false);
            if (row is null)
            {
                return null;
            }

            var protectedIds = await reader.ListProtectedUserIdsAsync(token).ConfigureAwait(false);
            return new FurionUserRow(Format(row.Id), row.Username, row.DisplayName, row.Email, row.IsEnabled, ToUtc(row.CreatedAt), protectedIds.Contains(row.Id));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string> CreateUserAsync(FurionUserCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await RunAsync(async (services, token) =>
        {
            var accounts = services.GetRequiredService<FurionIdentityAccountService>();
            var created = await accounts.CreateAsync(request.Username, request.DisplayName, request.Email, request.Password, TenantScope, token).ConfigureAwait(false);
            await RecordAsync(services, "user.create", "user", Format(created), token).ConfigureAwait(false);
            return Format(created);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> UpdateUserAsync(string userId, FurionUserUpdateRequest request, CancellationToken cancellationToken = default)
    {
        RequireId(userId);
        ArgumentNullException.ThrowIfNull(request);
        if (!TryParse(userId, out var id))
        {
            return false;
        }

        return await RunAsync(async (services, token) =>
        {
            var reader = services.GetRequiredService<FurionIdentityUserReader>();
            if (await reader.FindAsync(id, TenantScope, token).ConfigureAwait(false) is null)
            {
                return false;
            }

            await EnsureTargetWithinCallerAsync(services, id, token).ConfigureAwait(false);
            if (!request.IsEnabled && CurrentUserId == id)
            {
                throw FurionIdentityException.CannotDisableSelf();
            }

            var accounts = services.GetRequiredService<FurionIdentityAccountService>();
            if (!await accounts.UpdateAsync(id, TenantScope, request.DisplayName, request.Email, request.IsEnabled, token).ConfigureAwait(false))
            {
                return false;
            }

            await RecordAsync(services, "user.update", "user", Format(id), token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        RequireId(userId);
        if (!TryParse(userId, out var id))
        {
            return false;
        }

        return await RunAsync(async (services, token) =>
        {
            var reader = services.GetRequiredService<FurionIdentityUserReader>();
            if (await reader.FindAsync(id, TenantScope, token).ConfigureAwait(false) is null)
            {
                return false;
            }

            await EnsureTargetWithinCallerAsync(services, id, token).ConfigureAwait(false);
            if (CurrentUserId == id)
            {
                throw FurionIdentityException.CannotDeleteSelf();
            }

            var accounts = services.GetRequiredService<FurionIdentityAccountService>();
            if (!await accounts.DeleteAsync(id, TenantScope, token).ConfigureAwait(false))
            {
                return false;
            }

            await RecordAsync(services, "user.delete", "user", Format(id), token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> ResetUserPasswordAsync(string userId, string newPassword, CancellationToken cancellationToken = default)
    {
        RequireId(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(newPassword);
        if (!TryParse(userId, out var id))
        {
            return false;
        }

        return await RunAsync(async (services, token) =>
        {
            var reader = services.GetRequiredService<FurionIdentityUserReader>();
            if (await reader.FindAsync(id, TenantScope, token).ConfigureAwait(false) is null)
            {
                return false;
            }

            await EnsureTargetWithinCallerAsync(services, id, token).ConfigureAwait(false);
            var accounts = services.GetRequiredService<FurionIdentityAccountService>();
            if (!await accounts.ResetPasswordAsync(id, TenantScope, newPassword, token).ConfigureAwait(false))
            {
                return false;
            }

            await RecordAsync(services, "user.reset-password", "user", Format(id), token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionRoleRow>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        return await RunAsync(async (services, token) =>
        {
            var reader = services.GetRequiredService<FurionIdentityRoleReader>();
            var rows = await reader.ListAllAsync(token).ConfigureAwait(false);
            return (IReadOnlyList<FurionRoleRow>)[.. rows.Select(row => new FurionRoleRow(
                Format(row.Id),
                row.Name,
                row.Description,
                row.UserCount,
                row.PermissionCount,
                ToUtc(row.CreatedAt),
                IsProtectedRole(row.Name)))];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string> CreateRoleAsync(FurionRoleCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await RunAsync(async (services, token) =>
        {
            RequireHostDomain();
            if (IsProtectedRole(request.Name))
            {
                throw FurionIdentityException.RoleProtected();
            }

            var roleManager = services.GetRequiredService<RoleManager<FurionIdentityRole>>();
            var role = new FurionIdentityRole { Name = request.Name, Description = request.Description };
            var result = await roleManager.CreateAsync(role).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                throw MapRoleFailure(result, request.Name);
            }

            await RecordAsync(services, "role.create", "role", Format(role.Id), token).ConfigureAwait(false);
            return Format(role.Id);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> UpdateRoleAsync(string roleId, FurionRoleUpdateRequest request, CancellationToken cancellationToken = default)
    {
        RequireId(roleId);
        ArgumentNullException.ThrowIfNull(request);
        if (!TryParse(roleId, out var id))
        {
            return false;
        }

        return await RunAsync(async (services, token) =>
        {
            RequireHostDomain();
            var reader = services.GetRequiredService<FurionIdentityRoleReader>();
            var existing = await reader.FindAsync(id, token).ConfigureAwait(false);
            if (existing is null)
            {
                return false;
            }

            if (IsProtectedRole(existing.Name) || IsProtectedRole(request.Name))
            {
                throw FurionIdentityException.RoleProtected();
            }

            await EnsureCallerCanManageRoleAsync(services, id, token).ConfigureAwait(false);

            var roleManager = services.GetRequiredService<RoleManager<FurionIdentityRole>>();
            var role = await roleManager.FindByIdAsync(Format(id)).ConfigureAwait(false);
            if (role is null)
            {
                return false;
            }

            var db = services.GetRequiredService<FurionIdentityDbContext>();
            var renamed = !string.Equals(role.Name, request.Name, StringComparison.Ordinal);
            await using var transaction = await db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            role.Name = request.Name;
            role.Description = request.Description;
            var result = await roleManager.UpdateAsync(role).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                throw MapRoleFailure(result, request.Name);
            }

            if (renamed)
            {
                await RevokeRoleMembersAsync(services, id, token).ConfigureAwait(false);
            }

            await transaction.CommitAsync(token).ConfigureAwait(false);
            await RecordAsync(services, "role.update", "role", Format(id), token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteRoleAsync(string roleId, CancellationToken cancellationToken = default)
    {
        RequireId(roleId);
        if (!TryParse(roleId, out var id))
        {
            return false;
        }

        return await RunAsync(async (services, token) =>
        {
            RequireHostDomain();
            var reader = services.GetRequiredService<FurionIdentityRoleReader>();
            var existing = await reader.FindAsync(id, token).ConfigureAwait(false);
            if (existing is null)
            {
                return false;
            }

            if (IsProtectedRole(existing.Name))
            {
                throw FurionIdentityException.RoleProtected();
            }

            await EnsureCallerCanManageRoleAsync(services, id, token).ConfigureAwait(false);

            var affected = await reader.GetMemberIdsAsync(id, token).ConfigureAwait(false);
            var roleManager = services.GetRequiredService<RoleManager<FurionIdentityRole>>();
            var role = await roleManager.FindByIdAsync(Format(id)).ConfigureAwait(false);
            if (role is null)
            {
                return false;
            }

            var db = services.GetRequiredService<FurionIdentityDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var result = await roleManager.DeleteAsync(role).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                throw MapRoleFailure(result, existing.Name);
            }

            await RevokeUsersAsync(services, affected, token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);
            await RecordAsync(services, "role.delete", "role", Format(id), token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>?> GetRolePermissionsAsync(string roleId, CancellationToken cancellationToken = default)
    {
        RequireId(roleId);
        if (!TryParse(roleId, out var id))
        {
            return null;
        }

        return await RunAsync<IReadOnlyList<string>?>(async (services, token) =>
        {
            var permissions = services.GetRequiredService<FurionIdentityRolePermissionService>();
            return await permissions.GetPermissionsAsync(id, token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> SetRolePermissionsAsync(string roleId, IReadOnlyList<string> permissions, CancellationToken cancellationToken = default)
    {
        RequireId(roleId);
        ArgumentNullException.ThrowIfNull(permissions);
        if (!TryParse(roleId, out var id))
        {
            return false;
        }

        return await RunAsync(async (services, token) =>
        {
            RequireHostDomain();
            var reader = services.GetRequiredService<FurionIdentityRoleReader>();
            var role = await reader.FindAsync(id, token).ConfigureAwait(false);
            if (role is null)
            {
                return false;
            }

            if (IsProtectedRole(role.Name))
            {
                throw FurionIdentityException.RolePermissionsProtected();
            }

            await EnsureCallerCanManageRoleAsync(services, id, token).ConfigureAwait(false);

            var requested = permissions.Distinct(StringComparer.Ordinal).ToArray();
            if (requested.Any(static permission => string.IsNullOrWhiteSpace(permission) || permission.Length > 128))
            {
                throw FurionIdentityException.RolePermissionInvalid();
            }

            var declared = catalog.List().Select(static entry => entry.Code).ToHashSet(StringComparer.Ordinal);
            if (requested.Any(permission => !declared.Contains(permission)))
            {
                throw FurionIdentityException.RolePermissionInvalid();
            }

            var caller = CurrentContext?.User;
            if (caller?.Identity?.IsAuthenticated == true
                && requested.Any(permission => !FurionPermissionMatcher.Grants(caller, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
            {
                throw FurionIdentityException.RoleAssignmentEscalation();
            }

            var db = services.GetRequiredService<FurionIdentityDbContext>();
            var permissionService = services.GetRequiredService<FurionIdentityRolePermissionService>();
            await using var transaction = await db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            if (!await permissionService.ReplaceAsync(id, requested, token).ConfigureAwait(false))
            {
                return false;
            }

            await RevokeRoleMembersAsync(services, id, token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);
            await RecordAsync(services, "role.set-permissions", "role", Format(id), token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>?> GetUserRolesAsync(string userId, CancellationToken cancellationToken = default)
    {
        RequireId(userId);
        if (!TryParse(userId, out var id))
        {
            return null;
        }

        return await RunAsync(async (services, token) =>
        {
            var reader = services.GetRequiredService<FurionIdentityUserReader>();
            if (!await reader.IsRoleAssignableAsync(id, TenantScope, token).ConfigureAwait(false))
            {
                return null;
            }

            var directory = services.GetRequiredService<IFurionUserDirectory>();
            var rows = await directory.GetUserRolesAsync(id, tenant?.TenantId, token).ConfigureAwait(false);
            return (IReadOnlyList<string>)[.. rows.Select(static row => Format(row.RoleId))];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> SetUserRolesAsync(string userId, IReadOnlyList<string> roleIds, CancellationToken cancellationToken = default)
    {
        RequireId(userId);
        ArgumentNullException.ThrowIfNull(roleIds);
        if (!TryParse(userId, out var id))
        {
            return false;
        }

        return await RunAsync(async (services, token) =>
        {
            var requested = new List<int>(roleIds.Count);
            foreach (var roleId in roleIds)
            {
                RequireId(roleId);
                if (TryParse(roleId, out var parsed))
                {
                    requested.Add(parsed);
                }
            }

            if (requested.Count > MaxRolesPerAssignment)
            {
                throw FurionIdentityException.UserRolesInvalid();
            }

            var reader = services.GetRequiredService<FurionIdentityUserReader>();
            if (!await reader.IsRoleAssignableAsync(id, TenantScope, token).ConfigureAwait(false))
            {
                return false;
            }

            await EnsureTargetWithinCallerAsync(services, id, token).ConfigureAwait(false);
            await EnsureRoleAssignmentAllowedAsync(services, requested, token).ConfigureAwait(false);

            var administration = services.GetRequiredService<IFurionUserDirectoryAdministration>();
            if (!await administration.AssignUserRolesAsync(id, tenant?.TenantId, requested, token).ConfigureAwait(false))
            {
                return false;
            }

            await RecordAsync(services, "user.assign-roles", "user", Format(id), token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 在自建的插件作用域里执行一次操作
    /// </summary>
    /// <remarks>
    /// 身份域业务异常换成带身份插件标识的同类异常。
    /// </remarks>
    /// <typeparam name="TResult">操作结果类型</typeparam>
    /// <param name="operation">操作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    /// <exception cref="ArgumentNullException">操作为空时抛出</exception>
    /// <exception cref="FurionIdentityException">身份域业务失败时抛出，异常带身份插件标识</exception>
    private async Task<TResult> RunAsync<TResult>(Func<IServiceProvider, CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await using var scope = scopeFactory.CreateAsyncScope();
        try
        {
            return await operation(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (FurionIdentityException exception)
        {
            throw exception.WithSourcePlugin(pluginId);
        }
    }

    /// <summary>
    /// 当前调用者的用户标识
    /// </summary>
    private int? CurrentUserId =>
        int.TryParse(CurrentContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.Integer, CultureInfo.InvariantCulture, out var currentId)
            ? currentId
            : null;

    /// <summary>
    /// 记录一条管理写操作审计
    /// </summary>
    /// <param name="services">插件作用域服务</param>
    /// <param name="action">动作名</param>
    /// <param name="targetType">操作目标类型</param>
    /// <param name="targetId">操作目标标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>审计写入任务</returns>
    private Task RecordAsync(IServiceProvider services, string action, string targetType, string? targetId, CancellationToken cancellationToken) =>
        FurionIdentityAdministrationAudit.RecordAsync(
            services.GetService<IFurionAuthAuditStore>(),
            CurrentContext,
            tenant,
            timeProvider,
            logger,
            action,
            targetType,
            targetId,
            cancellationToken);

    /// <summary>
    /// 要求目标用户的权限不超过调用者当前权限
    /// </summary>
    /// <param name="services">插件作用域服务</param>
    /// <param name="userId">目标用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">目标用户权限超出调用者权限或取不到请求上下文时抛出</exception>
    private async Task EnsureTargetWithinCallerAsync(IServiceProvider services, int userId, CancellationToken cancellationToken)
    {
        var httpContext = CurrentContext;
        if (httpContext is null)
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }

        var directory = services.GetRequiredService<IFurionUserDirectory>();
        var roles = services.GetRequiredService<IFurionRoleStore>();
        var targetRoles = await directory.GetAllUserRolesAsync(userId, cancellationToken).ConfigureAwait(false);
        var granted = await roles.GetPermissionsForRoleIdsAsync([.. targetRoles.Select(static row => row.RoleId)], cancellationToken).ConfigureAwait(false);
        if (granted.Any(permission => !FurionPermissionMatcher.Grants(httpContext.User, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }
    }

    /// <summary>
    /// 校验待分配角色的权限不超过调用者
    /// </summary>
    /// <param name="services">插件作用域服务</param>
    /// <param name="roleIds">待分配角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">角色权限超出调用者权限或取不到已认证调用方时抛出</exception>
    private async Task EnsureRoleAssignmentAllowedAsync(IServiceProvider services, IReadOnlyList<int> roleIds, CancellationToken cancellationToken)
    {
        var httpContext = CurrentContext;
        if (httpContext?.User.Identity?.IsAuthenticated != true)
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }

        var roles = services.GetRequiredService<IFurionRoleStore>();
        var granted = await roles.GetPermissionsForRoleIdsAsync(roleIds, cancellationToken).ConfigureAwait(false);
        if (granted.Any(permission => !FurionPermissionMatcher.Grants(httpContext.User, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }
    }

    /// <summary>
    /// 校验调用者能管理目标角色
    /// </summary>
    /// <remarks>
    /// 目标角色已分配的权限必须都在调用者权限范围内。
    /// 未认证调用者交给授权管线处理，这里不重复拒绝。
    /// </remarks>
    /// <param name="services">插件作用域服务</param>
    /// <param name="roleId">目标角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">目标角色权限高于调用者时抛出</exception>
    private async Task EnsureCallerCanManageRoleAsync(IServiceProvider services, int roleId, CancellationToken cancellationToken)
    {
        var httpContext = CurrentContext;
        if (httpContext?.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var permissions = services.GetRequiredService<FurionIdentityRolePermissionService>();
        if (await permissions.GetPermissionsAsync(roleId, cancellationToken).ConfigureAwait(false) is not { } assigned)
        {
            return;
        }

        if (assigned.Any(permission => !FurionPermissionMatcher.Grants(httpContext.User, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }
    }

    /// <summary>
    /// 吊销指定角色全部成员的令牌
    /// </summary>
    /// <param name="services">插件作用域服务</param>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RevokeRoleMembersAsync(IServiceProvider services, int roleId, CancellationToken cancellationToken)
    {
        var reader = services.GetRequiredService<FurionIdentityRoleReader>();
        var members = await reader.GetMemberIdsAsync(roleId, cancellationToken).ConfigureAwait(false);
        await RevokeUsersAsync(services, members, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 吊销一批用户的令牌
    /// </summary>
    /// <param name="services">插件作用域服务</param>
    /// <param name="userIds">用户标识清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>吊销任务</returns>
    private static Task RevokeUsersAsync(IServiceProvider services, IReadOnlyCollection<int> userIds, CancellationToken cancellationToken) =>
        services.GetRequiredService<IFurionTokenRevoker>().RevokeManyAsync([.. userIds.Select(Format)], cancellationToken);

    /// <summary>
    /// 要求写操作发生在宿主域
    /// </summary>
    /// <exception cref="FurionIdentityException">当前请求属于某个租户时抛出</exception>
    private void RequireHostDomain()
    {
        if (!string.IsNullOrEmpty(tenant?.TenantId))
        {
            throw FurionIdentityException.RoleHostDomainRequired();
        }
    }

    /// <summary>
    /// 判断角色名是不是内置管理员角色
    /// </summary>
    /// <param name="name">角色名</param>
    /// <returns>是内置管理员角色时为真</returns>
    private static bool IsProtectedRole(string? name) =>
        string.Equals(name, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 把角色写入失败转成业务异常
    /// </summary>
    /// <param name="result">原生角色管理结果</param>
    /// <param name="roleName">请求里的角色名</param>
    /// <returns>身份域业务异常</returns>
    private static FurionIdentityException MapRoleFailure(IdentityResult result, string roleName) =>
        result.Errors.Any(static error => error.Code == "role.store_write_failed")
            ? FurionIdentityException.RoleStoreWriteFailed(string.Join("; ", result.Errors.Select(static error => error.Description)))
            : FurionIdentityException.RoleNameConflict(roleName);

    /// <summary>
    /// 校验标识不为空白
    /// </summary>
    /// <param name="value">标识</param>
    /// <exception cref="ArgumentException">标识为空或只含空白时抛出</exception>
    private static void RequireId(string value) => ArgumentException.ThrowIfNullOrWhiteSpace(value);

    /// <summary>
    /// 解析身份域的数字标识
    /// </summary>
    /// <param name="value">标识</param>
    /// <param name="id">解析出的数字标识</param>
    /// <returns>解析成功返回真</returns>
    private static bool TryParse(string value, out int id) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out id);

    /// <summary>
    /// 把数字标识写成契约用的文本标识
    /// </summary>
    /// <param name="id">数字标识</param>
    /// <returns>文本标识</returns>
    private static string Format(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 把数据库回读的时间转成协调世界时
    /// </summary>
    /// <param name="value">数据库回读的时间</param>
    /// <returns>协调世界时</returns>
    private static DateTimeOffset ToUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
