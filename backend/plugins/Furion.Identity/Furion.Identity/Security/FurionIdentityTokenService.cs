// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using JwtRegisteredClaimNames = Microsoft.IdentityModel.JsonWebTokens.JwtRegisteredClaimNames;

namespace Furion.Identity.Security;

/// <summary>
/// JWT 令牌的签发与校验
/// </summary>
/// <remarks>
/// 令牌内写入用户标识、用户名、角色、权限、令牌版本与租户。
/// 签名算法为 HS256，签发与校验共用同一密钥。
/// 校验要求签发方、受众与有效期匹配，失败一律返回空。
/// </remarks>
internal sealed class FurionIdentityTokenService
{
    /// <summary>
    /// 默认受众，值为 <c>furion</c>
    /// </summary>
    public const string DefaultAudience = "furion";

    /// <summary>
    /// 签名密钥最小字节数
    /// </summary>
    private const int MinimumSecretBytes = 32;

    /// <summary>
    /// 单枚令牌允许的最大角色声明数
    /// </summary>
    private const int MaximumRoleClaims = 64;

    /// <summary>
    /// 单枚令牌允许的最大权限声明数
    /// </summary>
    private const int MaximumPermissionClaims = 1024;

    /// <summary>
    /// 单枚令牌允许的声明总字节上限
    /// </summary>
    private const int MaximumClaimBytes = 4 * 1024;

    /// <summary>
    /// 校验令牌时允许的时钟偏差，值为零
    /// </summary>
    /// <remarks>
    /// 令牌时间严格校验，不留额外偏差。
    /// </remarks>
    private static readonly TimeSpan s_allowedClockSkew = TimeSpan.Zero;

    /// <summary>
    /// 令牌读写处理器
    /// </summary>
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    /// <summary>
    /// 签名密钥字节
    /// </summary>
    private readonly byte[] _key;

    /// <summary>
    /// 当前签名密钥标识，写进令牌头
    /// </summary>
    private readonly string _keyId;

    /// <summary>
    /// 令牌有效期，单位小时，默认 12
    /// </summary>
    private readonly int _lifetimeHours;

    /// <summary>
    /// 签发方
    /// </summary>
    private readonly string _issuer;

    /// <summary>
    /// 受众
    /// </summary>
    private readonly string _audience;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionIdentityTokenService> _logger;

    /// <summary>
    /// 时钟，签发与校验令牌都按它取当前时刻
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 创建令牌服务
    /// </summary>
    /// <param name="secret">签名密钥，至少 32 个随机字节的 base64 编码</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="issuer">签发方，不能为空</param>
    /// <param name="lifetimeHours">令牌有效期，单位小时，默认 12</param>
    /// <param name="timeProvider">时钟，默认空时用系统时钟</param>
    /// <param name="audience">受众，默认空时用 <c>furion</c></param>
    /// <exception cref="ArgumentNullException">签名密钥、签发方或日志记录器为空时抛出</exception>
    /// <exception cref="ArgumentException">签名密钥不合规或签发方为空或只含空白时抛出</exception>
    public FurionIdentityTokenService(string secret, ILogger<FurionIdentityTokenService> logger, string issuer, int lifetimeHours = 12, TimeProvider? timeProvider = null, string? audience = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        if (!FurionIdentityOptions.IsRandomBase64(secret))
        {
            throw new ArgumentException("Token signing secret must be the base64 encoding of at least 32 random bytes with at least 16 distinct byte values; generate one with openssl rand -base64 32. Hashing does not add entropy, so low-entropy values are rejected instead of being stretched.", nameof(secret));
        }

        var rawKey = Encoding.UTF8.GetBytes(secret);

        _key = SHA256.HashData(rawKey);
        _keyId = ComputeKeyId(_key);
        _lifetimeHours = lifetimeHours;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _issuer = issuer;
        _audience = string.IsNullOrWhiteSpace(audience) ? DefaultAudience : audience;
    }

    /// <summary>
    /// 当前签名密钥标识，即令牌头里的 <c>kid</c>
    /// </summary>
    /// <remarks>
    /// 取密钥摘要的前 16 字节十六进制，不含密钥本身，可安全写进令牌头与日志。
    /// </remarks>
    public string SigningKeyId => _keyId;

    /// <summary>
    /// 计算密钥标识
    /// </summary>
    /// <param name="key">密钥字节</param>
    /// <returns>前 16 字节的十六进制文本</returns>
    private static string ComputeKeyId(byte[] key) => Convert.ToHexStringLower(SHA256.HashData(key), 0, 16);

    /// <summary>
    /// 生成校验签名用的密钥集合
    /// </summary>
    /// <remarks>
    /// 校验只用当前密钥。
    /// </remarks>
    /// <returns>校验用密钥集合</returns>
    private IReadOnlyList<SecurityKey> BuildValidationKeys()
    {
        return [new SymmetricSecurityKey(_key) { KeyId = _keyId }];
    }

    /// <summary>
    /// 签发 JWT 令牌
    /// </summary>
    /// <param name="userId">用户主键</param>
    /// <param name="username">用户名</param>
    /// <param name="roles">角色名清单</param>
    /// <param name="permissions">权限标识清单</param>
    /// <returns>JWT 令牌字符串</returns>
    /// <exception cref="FurionIdentityException">角色、权限或声明总字节超过上限时抛出</exception>
    public string Issue(int userId, string username, IEnumerable<string> roles, IEnumerable<string> permissions)
        => Issue(userId, username, roles, permissions, 0, null);

    /// <summary>
    /// 签发令牌并写入令牌版本与租户
    /// </summary>
    /// <param name="userId">用户主键</param>
    /// <param name="username">用户名</param>
    /// <param name="roles">角色名清单</param>
    /// <param name="permissions">权限标识清单</param>
    /// <param name="tokenVersion">签发时的用户令牌版本</param>
    /// <param name="tenantId">当前租户标识，没有时为空</param>
    /// <returns>JWT 令牌字符串</returns>
    /// <exception cref="FurionIdentityException">角色、权限或声明总字节超过上限时抛出</exception>
    public string Issue(int userId, string username, IEnumerable<string> roles, IEnumerable<string> permissions, int tokenVersion, string? tenantId)
        => IssueWithExpiry(userId, username, roles, permissions, tokenVersion, tenantId).Token;

    /// <summary>
    /// 签发令牌并返回到期时刻
    /// </summary>
    /// <remarks>
    /// 声明超限时业务码为 <c>user.claims_exceeded</c>。
    /// </remarks>
    /// <param name="userId">用户主键</param>
    /// <param name="username">用户名</param>
    /// <param name="roles">角色名清单</param>
    /// <param name="permissions">权限标识清单</param>
    /// <param name="tokenVersion">签发时的用户令牌版本</param>
    /// <param name="tenantId">当前租户标识，没有时为空</param>
    /// <returns>JWT 字符串与到期时刻</returns>
    /// <exception cref="FurionIdentityException">角色、权限或声明总字节超过上限时抛出</exception>
    public (string Token, DateTimeOffset ExpiresAtUtc) IssueWithExpiry(int userId, string username, IEnumerable<string> roles, IEnumerable<string> permissions, int tokenVersion, string? tenantId)
    {
        var issuedAt = _timeProvider.GetUtcNow();
        var expiresAt = issuedAt.AddHours(_lifetimeHours);
        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString(CultureInfo.InvariantCulture)),
            new("name", username),
            new(FurionIdentityAuthenticationGate.TokenVersionClaimType, tokenVersion.ToString(CultureInfo.InvariantCulture)),
            new("jti", Guid.NewGuid().ToString("N")),
        };
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            claims.Add(new Claim(FurionDefaults.TenantClaimType, tenantId));
        }

        var roleClaims = roles.Where(static role => !string.IsNullOrWhiteSpace(role)).Distinct(StringComparer.Ordinal).ToArray();
        if (roleClaims.Length > MaximumRoleClaims)
        {
            throw FurionIdentityException.ClaimsExceeded("role", MaximumRoleClaims);
        }

        var permissionClaims = permissions.Where(static permission => !string.IsNullOrWhiteSpace(permission)).Distinct(StringComparer.Ordinal).ToArray();
        if (permissionClaims.Length > MaximumPermissionClaims)
        {
            throw FurionIdentityException.ClaimsExceeded("permission", MaximumPermissionClaims);
        }

        var claimBytes = 0;
        foreach (var claim in claims)
        {
            claimBytes += claim.Type.Length + claim.Value.Length + 2;
        }

        foreach (var role in roleClaims)
        {
            claimBytes += RoleClaimType.Length + role.Length + 2;
        }

        foreach (var permission in permissionClaims)
        {
            claimBytes += FurionIdentityAuthenticationGate.PermissionClaimType.Length + permission.Length + 2;
        }

        if (claimBytes > MaximumClaimBytes)
        {
            throw FurionIdentityException.ClaimsExceeded("total", MaximumClaimBytes);
        }

        claims.AddRange(roleClaims.Select(role => new Claim(RoleClaimType, role)));
        claims.AddRange(permissionClaims.Select(permission => new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, permission)));

        var signingKey = new SymmetricSecurityKey(_key) { KeyId = _keyId };
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _issuer,
            Audience = _audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256),
        };

        return (_handler.CreateToken(descriptor), expiresAt);
    }

    /// <summary>
    /// 角色声明类型
    /// </summary>
    /// <remarks>
    /// 签发与校验都走本常量，读取令牌声明时不要用 <see cref="ClaimTypes.Role" />。
    /// </remarks>
    internal const string RoleClaimType = "role";

    /// <summary>
    /// 校验令牌并解析用户声明
    /// </summary>
    /// <param name="token">令牌串</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>合法时返回用户标识与声明，否则为空</returns>
    public async Task<(int UserId, string Username, string[] Roles, string[] Permissions, int TokenVersion, string? TenantId)?> VerifyDetailedAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        try
        {
            var parameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKeys = BuildValidationKeys(),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                TryAllIssuerSigningKeys = true,
                RequireSignedTokens = true,
                RequireExpirationTime = true,
                ValidateIssuer = true,
                ValidIssuer = _issuer,
                ValidateAudience = true,
                ValidAudience = _audience,
                ValidateLifetime = true,
                ClockSkew = s_allowedClockSkew,
                LifetimeValidator = (notBefore, expires, _, _) =>
                {
                    var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
                    return (notBefore is null || notBefore <= utcNow + s_allowedClockSkew)
                        && (expires is null || expires > utcNow - s_allowedClockSkew);
                },
            };

            var result = await _handler.ValidateTokenAsync(token, parameters).ConfigureAwait(false);
            if (!result.IsValid || result.ClaimsIdentity is null)
            {
                _logger.LogDebug(result.Exception, "Token validation failed.");
                return null;
            }

            var identity = result.ClaimsIdentity;
            var sub = identity.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            var name = identity.FindFirst("name")?.Value;
            if (sub is null || name is null || !int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
            {
                return null;
            }

            var roles = identity.FindAll(RoleClaimType).Select(claim => claim.Value).ToArray();
            var permissions = identity.FindAll(FurionIdentityAuthenticationGate.PermissionClaimType).Select(claim => claim.Value).ToArray();
            var versionText = identity.FindFirst(FurionIdentityAuthenticationGate.TokenVersionClaimType)?.Value;
            if (string.IsNullOrEmpty(versionText) || !int.TryParse(versionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tokenVersion))
            {
                return null;
            }

            var tenantId = identity.FindFirst(FurionDefaults.TenantClaimType)?.Value;

            return (userId, name, roles, permissions, tokenVersion, tenantId);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Token validation failed.");
            return null;
        }
    }
}
