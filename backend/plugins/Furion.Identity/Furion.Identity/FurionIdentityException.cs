// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Responses;

namespace Furion.Identity;

/// <summary>
/// 身份域业务异常
/// </summary>
internal sealed class FurionIdentityException : FurionException
{
    /// <summary>
    /// 初始化身份域业务异常
    /// </summary>
    /// <param name="code">业务短码</param>
    /// <param name="message">异常消息</param>
    /// <param name="details">结构化细节，默认空</param>
    /// <param name="sourcePluginId">抛出方插件标识，默认空表示由边界按端点归属补齐</param>
    private FurionIdentityException(string code, string message, object? details = null, string? sourcePluginId = null)
        : base(code, message, null, sourcePluginId, details)
    {
    }

    /// <summary>
    /// 复制本异常并带上抛出方插件标识
    /// </summary>
    /// <remarks>
    /// 完整错误码按抛出方插件标识限定，调用方插件标识不参与拼码。
    /// </remarks>
    /// <param name="pluginId">抛出方插件标识</param>
    /// <returns>带抛出方插件标识的同类异常</returns>
    public FurionIdentityException WithSourcePlugin(string pluginId) => new(Code, Message, Details, pluginId);

    /// <summary>
    /// 用户名已存在
    /// </summary>
    /// <param name="username">冲突用户名</param>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException UsernameConflict(string username) =>
        new("user.username_conflict", $"The username '{username}' is already taken.", FurionResourceDenial.Conflict("username"));

    /// <summary>
    /// 用户写入与并发操作冲突
    /// </summary>
    /// <remarks>
    /// 本次写入没有保存。
    /// 重新读取用户后重试。
    /// </remarks>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException ConcurrentUpdate() =>
        new("user.concurrent_update", "The user was changed by another operation; reload it and retry.", FurionResourceDenial.Conflict("user"));

    /// <summary>
    /// 口令不满足口令策略
    /// </summary>
    /// <param name="details">未通过的策略说明</param>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException PasswordPolicyViolated(string details) =>
        new("user.password_policy", $"The password does not satisfy the identity password policy: {details}", FurionResourceDenial.Validation("password"));

    /// <summary>
    /// 用户不满足 Identity 用户校验器
    /// </summary>
    /// <param name="details">未通过的校验说明</param>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException UserValidationFailed(string details) =>
        new("user.validation_failed", $"The user does not satisfy the identity user validators: {details}", FurionResourceDenial.Validation("username"));

    /// <summary>
    /// 自助改密时当前口令不正确
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException CurrentPasswordIncorrect() =>
        new("user.current_password_incorrect", "The current password is incorrect, so the password was not changed.", FurionResourceDenial.Forbidden("currentPassword"));

    /// <summary>
    /// 不能停用自身
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException CannotDisableSelf() =>
        new("user.cannot_disable_self", "You cannot disable your own account.", FurionResourceDenial.Forbidden("isEnabled"));

    /// <summary>
    /// 最后一个启用用户受保护
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException LastEnabledGuard() =>
        new("user.last_enabled_guard", "At least one enabled user must remain.", FurionResourceDenial.Forbidden("isEnabled"));

    /// <summary>
    /// 创建「必须保留至少一个管理员」业务异常
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException LastAdminGuard() =>
        new("user.last_admin_guard", "At least one enabled administrator must remain.", FurionResourceDenial.Forbidden("roleIds"));

    /// <summary>
    /// 不能删除自身
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException CannotDeleteSelf() =>
        new("user.cannot_delete_self", "You cannot delete your own account.", FurionResourceDenial.Forbidden("id"));

    /// <summary>
    /// 写用户表遇到数据库写入冲突
    /// </summary>
    /// <remarks>
    /// 本次写入未生效，调用方重新加载后重试。
    /// </remarks>
    /// <param name="details">底层存储返回的说明</param>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException StoreWriteFailed(string details) =>
        new("user.store_write_failed", $"The user could not be saved because of a storage conflict; reload and retry: {details}", FurionResourceDenial.Conflict("user"));

    /// <summary>
    /// 写角色表遇到数据库写入冲突
    /// </summary>
    /// <remarks>
    /// 本次写入未生效，调用方重新加载后重试。
    /// </remarks>
    /// <param name="details">底层存储返回的说明</param>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException RoleStoreWriteFailed(string details) =>
        new("role.store_write_failed", $"The role could not be saved because of a storage conflict; reload and retry: {details}", FurionResourceDenial.Conflict("role"));

    /// <summary>
    /// 角色名已存在
    /// </summary>
    /// <param name="roleName">冲突角色名</param>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException RoleNameConflict(string roleName) =>
        new("role.name_conflict", $"The role name '{roleName}' is already taken.", FurionResourceDenial.Conflict("name"));

    /// <summary>
    /// 内置管理员角色受保护
    /// </summary>
    /// <remarks>
    /// 内置角色不能删除或更新。
    /// 其他角色不能改名为内置角色名，新建角色也不能同名。
    /// </remarks>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException RoleProtected() =>
        new("role.protected", "The built-in role cannot be deleted.", FurionResourceDenial.Forbidden("name"));

    /// <summary>
    /// 内置角色权限受保护，不可修改
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException RolePermissionsProtected() =>
        new("role.permissions_protected", "The built-in role permissions cannot be modified.", FurionResourceDenial.Forbidden("permissions"));

    /// <summary>
    /// 角色权限清单含无效或未登记的标识
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException RolePermissionInvalid() =>
        new("role.permission_invalid", "Every permission must be a declared permission from the active plugin permission catalog; the wildcard is reserved for the built-in administrator role.");

    /// <summary>
    /// 用户角色标识清单非法
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException UserRolesInvalid() =>
        new("user.roles_invalid", "The role identifier list is invalid or longer than the supported limit.");

    /// <summary>
    /// 角色、权限或声明总量超过单枚令牌上限
    /// </summary>
    /// <param name="claimName">超限的声明类别</param>
    /// <param name="limit">声明类别的上限</param>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException ClaimsExceeded(string claimName, int limit) =>
        new("user.claims_exceeded", $"The account carries more than {limit} {claimName} claims, which a single token cannot hold; remove some assignments before signing in again.");

    /// <summary>
    /// 角色是全局资源，只允许宿主域管理员改动
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException RoleHostDomainRequired() =>
        new("role.host_domain_required", "Roles are global. Only a host-domain administrator can create, update, delete or re-permission roles.", FurionResourceDenial.Forbidden("tenant"));

    /// <summary>
    /// 跨租户访问被拒绝
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException TenantForbidden() =>
        new("tenant.forbidden", "The requested tenant does not match the current tenant context.", FurionResourceDenial.Forbidden("tenant"));

    /// <summary>
    /// 分配的角色权限超出调用者当前权限
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException RoleAssignmentEscalation() =>
        new("role.assignment_escalation", "The assigned role grants permissions the caller does not hold.", FurionResourceDenial.Forbidden("roleIds"));

    /// <summary>
    /// 首次初始化已完成
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException SetupCompleted() =>
        new("setup.completed", "The identity database already has a user; the first administrator cannot be initialized again.", FurionResourceDenial.Conflict("setup"));

    /// <summary>
    /// 初始化令牌无效或已过期
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException SetupTokenInvalid() =>
        new("setup.token_invalid", "The setup token is invalid or expired.", FurionResourceDenial.Forbidden("token"));

    /// <summary>
    /// 首次初始化被并发操作占用
    /// </summary>
    /// <returns>身份域业务异常</returns>
    public static FurionIdentityException SetupConcurrent() =>
        new("setup.concurrent", "Another setup operation is already running.", FurionResourceDenial.Conflict("setup"));
}
