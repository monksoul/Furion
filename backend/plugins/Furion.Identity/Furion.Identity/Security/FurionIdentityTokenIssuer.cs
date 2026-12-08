// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Plugins.Scope;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Furion.Identity.Security;

/// <summary>
/// 令牌签发与刷新
/// </summary>
/// <remarks>
/// 访问令牌为自包含 JWT，刷新令牌为不可读随机串。
/// 刷新即轮换，旧刷新令牌立即作废，宽限期内重复提交按客户端重试。
/// 宽限期外重放会吊销整个用户的令牌族，对外只返回未授权。
/// </remarks>
internal sealed class FurionIdentityTokenIssuer : IFurionTokenIssuer
{
    /// <summary>
    /// 刷新令牌随机字节数
    /// </summary>
    private const int RefreshTokenBytes = 32;

    /// <summary>
    /// 身份域数据库上下文
    /// </summary>
    private readonly FurionIdentityDbContext _db;

    /// <summary>
    /// 令牌服务
    /// </summary>
    private readonly FurionIdentityTokenService _tokens;

    /// <summary>
    /// 插件选项
    /// </summary>
    private readonly FurionIdentityOptions _options;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 登录审计存储，空时不落审计
    /// </summary>
    private readonly IFurionAuthAuditStore? _audit;

    /// <summary>
    /// HTTP 上下文访问器，空时审计不带地址
    /// </summary>
    private readonly IHttpContextAccessor? _httpContextAccessor;

    /// <summary>
    /// 插件身份，空时审计提供方为空串
    /// </summary>
    private readonly IFurionPluginIdentity? _pluginIdentity;

    /// <summary>
    /// 租户成员关系存储
    /// </summary>
    private readonly IFurionTenantMembershipStore? _membership;

    /// <summary>
    /// 日志记录器，空时不记审计失败告警
    /// </summary>
    private readonly ILogger<FurionIdentityTokenIssuer>? _logger;

    /// <summary>
    /// 是否要求调用方处于认证方式调用链内
    /// </summary>
    private readonly bool _requireAuthenticationGrant;

    /// <summary>
    /// 签发授权读取面，空时视为无授权
    /// </summary>
    private readonly IFurionAuthenticationGrantAccessor? _grantAccessor;

    /// <summary>
    /// 轮换宽限期，10 秒
    /// </summary>
    /// <remarks>
    /// 宽限期内再次提交算客户端重试，不吊销整族。
    /// </remarks>
    private static readonly TimeSpan s_rotationGrace = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 创建令牌签发器
    /// </summary>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="tokens">令牌服务</param>
    /// <param name="settings">身份插件内部选项</param>
    /// <param name="timeProvider">时钟，默认空时用系统时钟</param>
    /// <param name="audit">登录审计存储，默认空时不落重放审计</param>
    /// <param name="httpContextAccessor">HTTP 上下文访问器，默认空时审计不带地址</param>
    /// <param name="pluginIdentity">插件身份，默认空时审计提供方为空串</param>
    /// <param name="logger">日志记录器，默认空时不记审计失败告警</param>
    /// <param name="membership">租户成员关系存储，默认空，宿主域用户不能取租户令牌</param>
    /// <param name="requireAuthenticationGrant">是否要求处于认证方式调用链内，默认真，测试时传假</param>
    /// <param name="grantAccessor">签发授权读取面，默认空时视为无授权</param>
    internal FurionIdentityTokenIssuer(FurionIdentityDbContext db, FurionIdentityTokenService tokens, FurionIdentitySettings settings, TimeProvider? timeProvider = null, IFurionAuthAuditStore? audit = null, IHttpContextAccessor? httpContextAccessor = null, IFurionPluginIdentity? pluginIdentity = null, ILogger<FurionIdentityTokenIssuer>? logger = null, IFurionTenantMembershipStore? membership = null, bool requireAuthenticationGrant = true, IFurionAuthenticationGrantAccessor? grantAccessor = null)
    {
        _db = db;
        _tokens = tokens;
        _options = settings.Value;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _audit = audit;
        _httpContextAccessor = httpContextAccessor;
        _pluginIdentity = pluginIdentity;
        _logger = logger;
        _membership = membership;
        _requireAuthenticationGrant = requireAuthenticationGrant;
        _grantAccessor = grantAccessor;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户标识为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionIdentityException">角色、权限或声明总字节超过上限时抛出</exception>
    public async Task<FurionTokenPair?> IssueAsync(string userId, string? tenantId = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (_requireAuthenticationGrant && !(_grantAccessor?.IsActive ?? false))
        {
            return null;
        }

        if (!int.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        var user = await _db.Users.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken).ConfigureAwait(false);
        if (user is null || !user.IsEnabled || !await CanAccessTenantAsync(user, tenantId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return await IssuePairAsync(user, tenantId, null, null, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">刷新令牌为 null 时抛出</exception>
    /// <exception cref="ArgumentException">刷新令牌为空或只含空白时抛出</exception>
    /// <exception cref="FurionIdentityException">角色、权限或声明总字节超过上限时抛出</exception>
    public async Task<FurionTokenPair?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        var hash = Hash(refreshToken);
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(token => token.TokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (stored is null || stored.ExpiresAt <= now || stored.AbsoluteExpiresAt <= now)
        {
            return null;
        }

        if (stored.RevokedAt is not null)
        {
            if (IsWithinRotationGrace(stored.RevokedAt.Value, now))
            {
                if (IsSameClient(stored))
                {
                    _logger?.LogInformation("Refresh token of user {UserId} was submitted again within the rotation grace window; treating it as a client retry.", stored.UserId);
                    return null;
                }

                await HandleRefreshTokenReuseAsync(stored, FurionAuthAuditOutcome.RefreshTokenReuseFromOtherClient, cancellationToken).ConfigureAwait(false);
                return null;
            }

            await HandleRefreshTokenReuseAsync(stored, FurionAuthAuditOutcome.RefreshTokenReuse, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var user = await _db.Users.FirstOrDefaultAsync(candidate => candidate.Id == stored.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || !user.IsEnabled || !await CanAccessTenantAsync(user, stored.TenantId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var rotated = await _db.RefreshTokens
            .Where(token => token.TokenHash == hash && token.RevokedAt == null)
            .ExecuteUpdateAsync(setter => setter.SetProperty(token => token.RevokedAt, now), cancellationToken)
            .ConfigureAwait(false);
        if (rotated != 1)
        {
            var revokedAt = await _db.RefreshTokens
                .Where(token => token.TokenHash == hash)
                .Select(token => token.RevokedAt)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (revokedAt is { } concurrent && IsWithinRotationGrace(concurrent, now))
            {
                if (IsSameClient(stored))
                {
                    _logger?.LogInformation("Refresh token of user {UserId} was rotated by a concurrent request within the rotation grace window; treating it as a client retry.", stored.UserId);
                    return null;
                }

                await HandleRefreshTokenReuseAsync(stored, FurionAuthAuditOutcome.RefreshTokenReuseFromOtherClient, cancellationToken).ConfigureAwait(false);
                return null;
            }

            await HandleRefreshTokenReuseAsync(stored, FurionAuthAuditOutcome.RefreshTokenReuse, cancellationToken).ConfigureAwait(false);
            return null;
        }

        return await IssuePairAsync(user, stored.TenantId, stored.AbsoluteExpiresAt, stored.ClientFingerprint, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 判断重提刷新令牌的客户端是否与签发时一致
    /// </summary>
    /// <remarks>
    /// 签发时没有客户端指纹的旧行按一致处理。
    /// </remarks>
    /// <param name="stored">已消耗的刷新令牌行</param>
    /// <returns>同一客户端返回真</returns>
    private bool IsSameClient(FurionIdentityRefreshToken stored)
    {
        if (string.IsNullOrEmpty(stored.ClientFingerprint))
        {
            return true;
        }

        return string.Equals(stored.ClientFingerprint, CurrentClientFingerprint(), StringComparison.Ordinal);
    }

    /// <summary>
    /// 计算当前请求的客户端指纹
    /// </summary>
    /// <remarks>
    /// 由客户端地址与用户代理散列得到，取不到请求时为空。
    /// </remarks>
    /// <returns>客户端指纹，无请求上下文时为空</returns>
    private string? CurrentClientFingerprint()
    {
        var context = _httpContextAccessor?.HttpContext;
        if (context is null)
        {
            return null;
        }

        var address = context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        var userAgent = context.Request.Headers.UserAgent.ToString();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address + "\n" + userAgent))).ToLowerInvariant();
    }

    /// <summary>
    /// 判断令牌消耗时间是否落在轮换宽限期内
    /// </summary>
    /// <param name="revokedAt">令牌被消耗的时间</param>
    /// <param name="now">当前时间</param>
    /// <returns>落在宽限期内返回真</returns>
    private static bool IsWithinRotationGrace(DateTime revokedAt, DateTime now) => now - revokedAt < s_rotationGrace;

    /// <summary>
    /// 处置已消耗刷新令牌的重放
    /// </summary>
    /// <remarks>
    /// 重放登记与整族吊销同事务，任一失败一起回滚。
    /// 吊销失败只记日志并返回，下次重放重新处置。
    /// </remarks>
    /// <param name="stored">已消耗的刷新令牌行</param>
    /// <param name="outcome">审计结局</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task HandleRefreshTokenReuseAsync(FurionIdentityRefreshToken stored, FurionAuthAuditOutcome outcome, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var claimed = await _db.RefreshTokens
                .Where(token => token.TokenHash == stored.TokenHash && token.ReuseReportedAt == null)
                .ExecuteUpdateAsync(setter => setter.SetProperty(token => token.ReuseReportedAt, now.UtcDateTime), cancellationToken)
                .ConfigureAwait(false);
            if (claimed != 1)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            await FurionIdentityTokenRevocation.RevokeWithinTransactionAsync(_db, new[] { stored.UserId }, now, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            _logger?.LogWarning(error, "The refresh-token reuse was not recorded because its token family could not be revoked; the next replay will be handled again.");
            return;
        }

        await RecordReuseAuditAsync(stored, outcome, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 记录刷新令牌重放安全审计
    /// </summary>
    /// <param name="stored">被重放的刷新令牌行</param>
    /// <param name="outcome">审计结局</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RecordReuseAuditAsync(FurionIdentityRefreshToken stored, FurionAuthAuditOutcome outcome, CancellationToken cancellationToken)
    {
        if (_audit is null)
        {
            return;
        }

        try
        {
            var username = await _db.Users.Where(user => user.Id == stored.UserId)
                .Select(user => user.Username)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            await _audit.RecordAsync(new FurionAuthAuditEntry(
                _timeProvider.GetUtcNow(),
                _pluginIdentity?.PluginId ?? string.Empty,
                username ?? string.Empty,
                stored.UserId,
                stored.TenantId,
                outcome,
                _httpContextAccessor?.HttpContext?.Connection.RemoteIpAddress?.ToString()), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            _logger?.LogWarning(error, "Failed to persist the refresh-token reuse audit entry; the token family was already revoked.");
        }
    }

    /// <summary>
    /// 判断用户能否取得指定租户的令牌
    /// </summary>
    /// <remarks>
    /// 租户用户只能取自己租户的令牌。
    /// 宿主域用户取租户令牌时必须仍是对方租户的成员。
    /// </remarks>
    /// <param name="user">用户实体</param>
    /// <param name="tenantId">请求的租户标识，空表示宿主域</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可以签发时为真</returns>
    private async Task<bool> CanAccessTenantAsync(FurionIdentityUser user, string? tenantId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(tenantId))
        {
            return user.TenantId is null;
        }

        if (user.TenantId is not null)
        {
            return string.Equals(user.TenantId, tenantId, StringComparison.Ordinal);
        }

        return _membership is not null && await _membership.IsMemberAsync(user.Id, tenantId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 为用户签发访问令牌与刷新令牌
    /// </summary>
    /// <param name="user">用户实体</param>
    /// <param name="tenantId">当前租户标识，没有时为空</param>
    /// <param name="absoluteExpiresAt">会话绝对到期时刻，首次签发时为空表示按选项起算</param>
    /// <param name="clientFingerprint">客户端指纹，为空时取当前请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>令牌对</returns>
    private async Task<FurionTokenPair> IssuePairAsync(FurionIdentityUser user, string? tenantId, DateTime? absoluteExpiresAt, string? clientFingerprint, CancellationToken cancellationToken)
    {
        var tenantKey = tenantId ?? string.Empty;
        var roleIds = await _db.UserRoles.AsNoTracking()
            .Where(link => link.UserId == user.Id && (link.TenantId == string.Empty || link.TenantId == tenantKey))
            .Select(link => link.RoleId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var roles = await _db.Roles.AsNoTracking().Where(role => roleIds.Contains(role.Id)).Select(role => role.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        var permissions = await _db.RolePermissions.AsNoTracking().Where(link => roleIds.Contains(link.RoleId)).Select(link => link.Permission).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);

        var access = _tokens.IssueWithExpiry(user.Id, user.Username, roles, permissions, user.TokenVersion, tenantId);

        var refresh = GenerateRefreshToken();
        var now = _timeProvider.GetUtcNow();
        var refreshExpiresAt = now.AddDays(_options.RefreshTokenLifetimeDays);
        _db.RefreshTokens.Add(new FurionIdentityRefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(refresh),
            TenantId = tenantId,
            ExpiresAt = refreshExpiresAt.UtcDateTime,
            AbsoluteExpiresAt = absoluteExpiresAt ?? now.AddDays(_options.RefreshTokenAbsoluteLifetimeDays).UtcDateTime,
            ClientFingerprint = clientFingerprint ?? CurrentClientFingerprint()
        });
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new FurionTokenPair(access.Token, refresh, access.ExpiresAtUtc, refreshExpiresAt);
    }

    /// <summary>
    /// 生成不可读刷新令牌
    /// </summary>
    /// <returns>刷新令牌原文</returns>
    private static string GenerateRefreshToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(RefreshTokenBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// 计算刷新令牌散列
    /// </summary>
    /// <param name="token">刷新令牌原文</param>
    /// <returns>散列文本</returns>
    private static string Hash(string token)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
