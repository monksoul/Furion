// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Security;

/// <summary>
/// 身份域认证方式
/// </summary>
/// <remarks>
/// 凭据无效、用户停用、锁定期间或租户不符时返回空。
/// 数据库故障照常抛出。
/// </remarks>
internal sealed class FurionIdentityAuthenticationScheme : IFurionAuthenticationScheme
{
    /// <summary>
    /// 登录请求体类型
    /// </summary>
    internal static readonly Type LoginRequestBodyType = typeof(IdentityCredentials);

    /// <summary>
    /// 登录用户名长度上限
    /// </summary>
    /// <remarks>
    /// 超长用户名直接拒绝，不进入限流与数据库查询。
    /// </remarks>
    private const int MaxUsernameLength = FurionIdentityUsernamePolicy.MaximumLength;

    /// <summary>
    /// 登录口令长度上限
    /// </summary>
    /// <remarks>
    /// 超长口令直接拒绝，不进入口令哈希校验。
    /// </remarks>
    private const int MaxPasswordLength = FurionIdentityPasswordPolicy.MaximumLength;

    /// <summary>
    /// 口令哈希器
    /// </summary>
    private readonly IPasswordHasher<FurionIdentityUser> _hasher;

    /// <summary>
    /// 令牌签发面
    /// </summary>
    private readonly IFurionTokenIssuer _issuer;

    /// <summary>
    /// 登录失败限流
    /// </summary>
    private readonly IFurionIdentityLoginThrottle _throttle;

    /// <summary>
    /// 登录审计存储
    /// </summary>
    private readonly IFurionAuthAuditStore _audit;

    /// <summary>
    /// 租户成员关系存储
    /// </summary>
    private readonly IFurionTenantMembershipStore _membership;

    /// <summary>
    /// 登录管理器
    /// </summary>
    private readonly SignInManager<FurionIdentityUser> _signInManager;

    /// <summary>
    /// 角色与权限存储
    /// </summary>
    private readonly IFurionRoleStore _roles;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionIdentityAuthenticationScheme> _logger;

    /// <summary>
    /// 初始管理员凭据通知
    /// </summary>
    private readonly FurionIdentityInitialAdminNotice? _initialAdminNotice;

    /// <summary>
    /// 持久锁定退避记录
    /// </summary>
    private readonly FurionIdentityPersistentLockoutBackoff _persistentLockoutBackoff;

    /// <summary>
    /// 创建身份域认证方式
    /// </summary>
    /// <param name="hasher">口令哈希器</param>
    /// <param name="issuer">令牌签发面</param>
    /// <param name="throttle">登录失败限流</param>
    /// <param name="audit">登录审计存储</param>
    /// <param name="membership">租户成员关系存储</param>
    /// <param name="signInManager">登录管理器</param>
    /// <param name="roles">角色与权限存储</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
    /// <param name="initialAdminNotice">初始管理员凭据通知，默认空，初始管理员登录后删除凭据文件</param>
    /// <param name="persistentLockoutBackoff">持久锁定退避记录，默认空时新建本实例专用记录</param>
    public FurionIdentityAuthenticationScheme(
        IPasswordHasher<FurionIdentityUser> hasher,
        IFurionTokenIssuer issuer,
        IFurionIdentityLoginThrottle throttle,
        IFurionAuthAuditStore audit,
        IFurionTenantMembershipStore membership,
        SignInManager<FurionIdentityUser> signInManager,
        IFurionRoleStore roles,
        ILogger<FurionIdentityAuthenticationScheme> logger,
        TimeProvider? timeProvider = null,
        FurionIdentityInitialAdminNotice? initialAdminNotice = null,
        FurionIdentityPersistentLockoutBackoff? persistentLockoutBackoff = null)
    {
        _hasher = hasher;
        _issuer = issuer;
        _throttle = throttle;
        _audit = audit;
        _membership = membership;
        _signInManager = signInManager;
        _roles = roles;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _initialAdminNotice = initialAdminNotice;
        _persistentLockoutBackoff = persistentLockoutBackoff ?? new FurionIdentityPersistentLockoutBackoff();
        FurionIdentityTimingEqualizer.Prepare(_hasher);
    }

    /// <inheritdoc />
    public bool SupportsChallenge => false;

    /// <inheritdoc />
    public bool SupportsSetup => true;

    /// <inheritdoc />
    public string? TokenAuthorityPluginId => null;

    /// <inheritdoc />
    public Type? LoginRequestType => LoginRequestBodyType;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">认证上下文为空时抛出</exception>
    public async Task<FurionLoginResult?> AuthenticateAsync(FurionAuthenticationContext context, object? credentials, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (credentials is not IdentityCredentials login
            || string.IsNullOrWhiteSpace(login.Username)
            || string.IsNullOrWhiteSpace(login.Password)
            || login.Username.Length > MaxUsernameLength
            || login.Password.Length > MaxPasswordLength)
        {
            return null;
        }

        var clientAddress = context.HttpContext?.Connection.RemoteIpAddress?.ToString();
        if (await _throttle.IsLockedAsync(login.Username, clientAddress, cancellationToken).ConfigureAwait(false))
        {
            if (_throttle.ShouldAuditLockout(login.Username, clientAddress))
            {
                await RecordAuditAsync(context, login.Username, null, FurionAuthAuditOutcome.LockedOut, cancellationToken).ConfigureAwait(false);
            }

            return null;
        }

        var user = await _signInManager.UserManager.FindByNameAsync(login.Username).ConfigureAwait(false);
        if (user is null
            || !user.IsEnabled
            || (user.TenantId is not null
                && !string.Equals(user.TenantId, context.TenantId, StringComparison.Ordinal)))
        {
            FurionIdentityTimingEqualizer.ConsumeVerificationTime(_hasher, login.Password);
            await _throttle.RecordFailureAsync(login.Username, clientAddress, cancellationToken).ConfigureAwait(false);
            await RecordAuditAsync(context, login.Username, null, FurionAuthAuditOutcome.Failed, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var tenantId = user.TenantId ?? context.TenantId;
        var normalizedUserName = login.Username.Trim().ToUpperInvariant();

        if (await _signInManager.UserManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            FurionIdentityTimingEqualizer.ConsumeVerificationTime(_hasher, login.Password);
            await RecordAuditAsync(context, login.Username, user.Id, FurionAuthAuditOutcome.LockedOut, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var passwordResult = await _signInManager.CheckPasswordSignInAsync(user, login.Password, lockoutOnFailure: true).ConfigureAwait(false);
        if (!passwordResult.Succeeded)
        {
            if (passwordResult.IsLockedOut)
            {
                _persistentLockoutBackoff.Record(normalizedUserName, _timeProvider.GetUtcNow());
                await ApplyLockoutEscalationAsync(user, normalizedUserName).ConfigureAwait(false);
                await RecordAuditAsync(context, login.Username, user.Id, FurionAuthAuditOutcome.LockedOut, cancellationToken).ConfigureAwait(false);
                return null;
            }

            await _throttle.RecordFailureAsync(login.Username, clientAddress, cancellationToken).ConfigureAwait(false);
            await RecordAuditAsync(context, login.Username, user.Id, FurionAuthAuditOutcome.Failed, cancellationToken).ConfigureAwait(false);
            return null;
        }

        if (user.TenantId is null
            && !string.IsNullOrEmpty(context.TenantId)
            && !await _membership.IsMemberAsync(user.Id, context.TenantId, cancellationToken).ConfigureAwait(false))
        {
            await _throttle.RecordFailureAsync(login.Username, clientAddress, cancellationToken).ConfigureAwait(false);
            await RecordAuditAsync(context, login.Username, user.Id, FurionAuthAuditOutcome.Failed, cancellationToken).ConfigureAwait(false);
            return null;
        }

        await _throttle.ResetAsync(login.Username, cancellationToken).ConfigureAwait(false);
        _persistentLockoutBackoff.ResetFor(normalizedUserName);

        var pair = await _issuer.IssueAsync(user.Id.ToString(CultureInfo.InvariantCulture), tenantId, cancellationToken).ConfigureAwait(false);
        if (pair is null)
        {
            await RecordAuditAsync(context, login.Username, user.Id, FurionAuthAuditOutcome.Failed, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var roles = await _roles.GetRolesAsync(user.Id, tenantId ?? string.Empty, cancellationToken).ConfigureAwait(false);

        await RecordAuditAsync(context, login.Username, user.Id, FurionAuthAuditOutcome.Succeeded, cancellationToken).ConfigureAwait(false);
        _initialAdminNotice?.DeleteFor(user.Username);
        return new FurionLoginResult(CreatePrincipal(user, roles, tenantId), pair);
    }

    /// <summary>
    /// 按退避窗口内的锁定次数放大持久锁定时长
    /// </summary>
    /// <remarks>
    /// 预算内的锁定保持原生时长。
    /// 超出预算后每次翻倍，最长 24 小时。
    /// </remarks>
    /// <param name="user">被锁定的账号</param>
    /// <param name="normalizedUserName">规范化用户名</param>
    private async Task ApplyLockoutEscalationAsync(FurionIdentityUser user, string normalizedUserName)
    {
        var now = _timeProvider.GetUtcNow();
        var occurrences = _persistentLockoutBackoff.CountWithin(normalizedUserName, now);
        var excess = occurrences - FurionIdentityPersistentLockoutBackoff.MaxPersistentLockoutsPerWindow;
        if (excess <= 0)
        {
            return;
        }

        var baseDuration = _signInManager.UserManager.Options.Lockout.DefaultLockoutTimeSpan;
        var multiplier = 1L << Math.Min(excess, 6);
        var capTicks = TimeSpan.FromHours(FurionIdentityPersistentLockoutBackoff.MaxLockoutHours).Ticks;
        var target = now + TimeSpan.FromTicks(Math.Min(baseDuration.Ticks * multiplier, capTicks));
        var current = await _signInManager.UserManager.GetLockoutEndDateAsync(user).ConfigureAwait(false);
        if (current is null || current < target)
        {
            _ = await _signInManager.UserManager.SetLockoutEndDateAsync(user, target).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 构造登录成功后的原生主体
    /// </summary>
    /// <remarks>
    /// 声明含用户标识、用户名、显示名、邮箱、角色、租户与必须先修改口令标记。
    /// 显示名、邮箱与租户为空时不写入声明。
    /// </remarks>
    /// <param name="user">登录成功的用户</param>
    /// <param name="roles">角色名清单</param>
    /// <param name="tenantId">租户标识，空表示宿主域</param>
    /// <returns>已认证的原生主体</returns>
    private static ClaimsPrincipal CreatePrincipal(FurionIdentityUser user, IReadOnlyList<string> roles, string? tenantId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, user.Username)
        };
        if (!string.IsNullOrWhiteSpace(user.DisplayName))
        {
            claims.Add(new Claim(FurionDefaults.DisplayNameClaimType, user.DisplayName));
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
        }

        claims.AddRange(roles.Where(static role => !string.IsNullOrWhiteSpace(role)).Select(static role => new Claim(ClaimTypes.Role, role)));
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            claims.Add(new Claim(FurionDefaults.TenantClaimType, tenantId));
        }

        if (user.MustChangePassword)
        {
            claims.Add(new Claim(FurionIdentityAuthenticationGate.MustChangePasswordClaimType, bool.TrueString));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "furion"));
    }

    /// <summary>
    /// 追加登录审计，失败不影响登录结论
    /// </summary>
    /// <param name="context">认证方式上下文</param>
    /// <param name="username">尝试或命中的用户名</param>
    /// <param name="userId">命中的用户标识，未命中时为空</param>
    /// <param name="outcome">登录结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RecordAuditAsync(FurionAuthenticationContext context, string username, int? userId, FurionAuthAuditOutcome outcome, CancellationToken cancellationToken)
    {
        await FurionIdentityAudit.TryRecordAsync(
            _audit,
            new FurionAuthAuditEntry(
                _timeProvider.GetUtcNow(),
                context.PluginId,
                username,
                userId,
                context.TenantId,
                outcome,
                context.HttpContext.Connection.RemoteIpAddress?.ToString()),
            _logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 构造跳转地址
    /// </summary>
    /// <remarks>
    /// 本方式只支持本地账号，不支持外部跳转。
    /// </remarks>
    /// <param name="context">认证方式上下文</param>
    /// <param name="state">防伪状态值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>始终为空</returns>
    public Task<Uri?> BuildChallengeUrlAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
        => Task.FromResult<Uri?>(null);

    /// <summary>
    /// 处理跳转回调
    /// </summary>
    /// <remarks>
    /// 本方式只支持本地账号，不支持外部回调。
    /// </remarks>
    /// <param name="context">认证方式上下文</param>
    /// <param name="state">防伪状态值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>始终为空</returns>
    public Task<FurionLoginResult?> HandleCallbackAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
        => Task.FromResult<FurionLoginResult?>(null);
}
