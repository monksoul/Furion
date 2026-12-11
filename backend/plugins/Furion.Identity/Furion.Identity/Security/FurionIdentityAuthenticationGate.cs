// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Security;

/// <summary>
/// 校验令牌并检查用户权限
/// </summary>
/// <remarks>
/// 令牌版本与库中当前版本不一致即无效。
/// </remarks>
internal sealed class FurionIdentityAuthenticationGate : IFurionAuthenticationGate
{
    /// <summary>
    /// 权限声明类型
    /// </summary>
    public const string PermissionClaimType = FurionDefaults.PermissionClaimType;

    /// <summary>
    /// 令牌版本声明类型
    /// </summary>
    public const string TokenVersionClaimType = "furion:token_version";

    /// <summary>
    /// 必须先修改口令的声明类型
    /// </summary>
    public const string MustChangePasswordClaimType = FurionDefaults.MustChangePasswordClaimType;

    /// <summary>
    /// 通配权限标识，持有时放行全部权限检查
    /// </summary>
    public const string WildcardPermission = FurionDefaults.WildcardPermission;

    /// <summary>
    /// 令牌服务
    /// </summary>
    private readonly FurionIdentityTokenService _tokens;

    /// <summary>
    /// 身份域数据库上下文
    /// </summary>
    private readonly FurionIdentityDbContext _db;

    /// <summary>
    /// 当前请求的租户上下文
    /// </summary>
    private readonly IFurionTenant _tenant;

    /// <summary>
    /// 创建认证守门
    /// </summary>
    /// <param name="tokens">令牌服务</param>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="tenant">当前请求的租户上下文</param>
    public FurionIdentityAuthenticationGate(FurionIdentityTokenService tokens, FurionIdentityDbContext db, IFurionTenant tenant)
    {
        _tokens = tokens;
        _db = db;
        _tenant = tenant;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 令牌无效、租户不一致、用户不存在、已停用或令牌版本不符时返回空。
    /// </remarks>
    public async Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        var verified = await _tokens.VerifyDetailedAsync(token, cancellationToken).ConfigureAwait(false);
        if (verified is null)
        {
            return null;
        }

        var (userId, username, roles, permissions, tokenVersion, tenantId) = verified.Value;
        if (!string.Equals(tenantId, _tenant.TenantId, StringComparison.Ordinal))
        {
            return null;
        }

        var current = await _db.Users.AsNoTracking().Where(user => user.Id == userId).Select(user => new { user.TokenVersion, user.IsEnabled, user.DisplayName, user.Email, user.MustChangePassword }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (current is null || !current.IsEnabled || current.TokenVersion != tokenVersion)
        {
            return null;
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, username)
        };
        if (!string.IsNullOrWhiteSpace(current.DisplayName))
        {
            claims.Add(new Claim(FurionDefaults.DisplayNameClaimType, current.DisplayName));
        }

        if (!string.IsNullOrWhiteSpace(current.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, current.Email));
        }

        claims.AddRange(roles.Where(static role => !string.IsNullOrWhiteSpace(role)).Select(role => new Claim(ClaimTypes.Role, role)));
        claims.AddRange(permissions.Where(static permission => !string.IsNullOrWhiteSpace(permission)).Select(permission => new Claim(PermissionClaimType, permission)));
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            claims.Add(new Claim(FurionDefaults.TenantClaimType, tenantId));
        }

        if (current.MustChangePassword)
        {
            claims.Add(new Claim(MustChangePasswordClaimType, bool.TrueString));
        }

        var identity = new ClaimsIdentity(claims, "furion");
        return new ClaimsPrincipal(identity);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 所需权限标识为空时仅要求已登录。
    /// 必须先修改口令的账号对所有非空权限检查返回假。
    /// 持有精确权限码、通配 <c>*</c> 或父级 <c>manage</c> 时放行。
    /// </remarks>
    /// <exception cref="ArgumentNullException">主体为空时抛出</exception>
    public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (principal.Identity?.IsAuthenticated != true)
        {
            return Task.FromResult(false);
        }

        if (string.IsNullOrEmpty(permission))
        {
            return Task.FromResult(true);
        }

        if (principal.HasClaim(static claim => claim.Type == MustChangePasswordClaimType))
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(FurionPermissionMatcher.Grants(principal, permission, PermissionClaimType));
    }
}
