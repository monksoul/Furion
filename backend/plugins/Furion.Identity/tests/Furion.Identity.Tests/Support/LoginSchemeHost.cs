// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using System.Net;

namespace Furion.Identity.Tests.Support;

/// <summary>
/// 登录认证方式的最小宿主
/// </summary>
/// <remarks>
/// 只装登录链路真正用到的服务，用户管理器、登录管理器、口令哈希器与插件侧端口替身。
/// 用户存储是内存实现，登录链路的每个分支都能被单独驱动。
/// </remarks>
internal sealed class LoginSchemeHost : IDisposable
{
    /// <summary>
    /// 认证方式标识，测试里用身份插件标识
    /// </summary>
    private const string AuthenticationProviderId = "furion-identity";

    /// <summary>
    /// 服务提供器
    /// </summary>
    private readonly ServiceProvider _provider;

    /// <summary>
    /// 初始化登录认证方式宿主
    /// </summary>
    /// <param name="hasher">口令哈希器，默认空表示用原生实现</param>
    private LoginSchemeHost(IPasswordHasher<FurionIdentityUser>? hasher = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        var store = new LoginUserStore();
        UserStore = store;
        services.AddSingleton<IUserStore<FurionIdentityUser>>(store);
        services.AddSingleton(hasher ?? new PasswordHasher<FurionIdentityUser>());
        services.AddIdentityCore<FurionIdentityUser>().AddSignInManager();
        _provider = services.BuildServiceProvider();

        var resolvedHasher = _provider.GetRequiredService<IPasswordHasher<FurionIdentityUser>>();
        Hasher = resolvedHasher;
        Users = _provider.GetRequiredService<UserManager<FurionIdentityUser>>();
        var signInManager = _provider.GetRequiredService<SignInManager<FurionIdentityUser>>();
        Scheme = new FurionIdentityAuthenticationScheme(
            resolvedHasher,
            Issuer,
            Throttle,
            Audit,
            Membership,
            signInManager,
            Roles,
            NullLogger<FurionIdentityAuthenticationScheme>.Instance,
            TimeProvider.System);
    }

    /// <summary>
    /// 用户存储
    /// </summary>
    public LoginUserStore UserStore { get; }

    /// <summary>
    /// 用户管理器
    /// </summary>
    public UserManager<FurionIdentityUser> Users { get; }

    /// <summary>
    /// 口令哈希器
    /// </summary>
    public IPasswordHasher<FurionIdentityUser> Hasher { get; }

    /// <summary>
    /// 被测试的认证方式
    /// </summary>
    public FurionIdentityAuthenticationScheme Scheme { get; }

    /// <summary>
    /// 登录限流替身
    /// </summary>
    public RecordingLoginThrottle Throttle { get; } = new();

    /// <summary>
    /// 登录审计存储
    /// </summary>
    public InMemoryAuthAuditStore Audit { get; } = new();

    /// <summary>
    /// 租户成员关系存储
    /// </summary>
    public InMemoryTenantMembershipStore Membership { get; } = new();

    /// <summary>
    /// 角色与权限存储
    /// </summary>
    public InMemoryRoleStore Roles { get; } = new();

    /// <summary>
    /// 令牌签发替身
    /// </summary>
    public RecordingTokenIssuer Issuer { get; } = new();

    /// <summary>
    /// 创建宿主
    /// </summary>
    /// <param name="hasher">口令哈希器，默认空表示用原生实现</param>
    /// <returns>登录认证方式宿主</returns>
    public static LoginSchemeHost Create(IPasswordHasher<FurionIdentityUser>? hasher = null) => new(hasher);

    /// <summary>
    /// 写入一个可登录用户
    /// </summary>
    /// <param name="username">用户名</param>
    /// <param name="password">明文口令</param>
    /// <param name="enabled">是否启用，默认真</param>
    /// <param name="tenantId">所属租户，空表示宿主域用户</param>
    /// <returns>写入的用户</returns>
    public FurionIdentityUser AddUser(string username, string password, bool enabled = true, string? tenantId = null)
    {
        var user = new FurionIdentityUser
        {
            Id = UserStore.NextId(),
            Username = username,
            DisplayName = username,
            IsEnabled = enabled,
            TenantId = tenantId
        };
        user.PasswordHash = Hasher.HashPassword(user, password);
        UserStore.Add(user);
        return user;
    }

    /// <summary>
    /// 创建一次登录调用的认证上下文
    /// </summary>
    /// <param name="tenantId">请求携带的租户标识，空表示宿主域请求</param>
    /// <returns>认证上下文</returns>
    public FurionAuthenticationContext CreateContext(string? tenantId = null)
    {
        var httpContext = new DefaultHttpContext { RequestServices = _provider };
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        return new FurionAuthenticationContext(httpContext, AuthenticationProviderId, tenantId);
    }

    /// <summary>
    /// 读取最近的审计结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按时间倒序的审计结果</returns>
    public async Task<IReadOnlyList<FurionAuthAuditOutcome>> RecentOutcomesAsync(CancellationToken cancellationToken = default)
    {
        var entries = await Audit.GetRecentAsync(50, cancellationToken);
        return [.. entries.Select(static entry => entry.Outcome)];
    }

    /// <inheritdoc />
    public void Dispose() => _provider.Dispose();

    /// <summary>
    /// 内存用户存储
    /// </summary>
    /// <remarks>
    /// 同时实现原生锁定存储。
    /// </remarks>
    internal sealed class LoginUserStore : IUserStore<FurionIdentityUser>, IUserPasswordStore<FurionIdentityUser>, IUserLockoutStore<FurionIdentityUser>
    {
        /// <summary>
        /// 已写入用户，按主键索引
        /// </summary>
        private readonly Dictionary<int, FurionIdentityUser> _users = [];

        /// <summary>
        /// 每个用户的原生锁定截止时刻
        /// </summary>
        private readonly Dictionary<int, DateTimeOffset?> _lockoutEnds = [];

        /// <summary>
        /// 每个用户的连续失败次数
        /// </summary>
        private readonly Dictionary<int, int> _accessFailedCounts = [];

        /// <summary>
        /// 下一个主键
        /// </summary>
        private int _nextId = 1;

        /// <summary>
        /// 取下一个主键
        /// </summary>
        /// <returns>主键</returns>
        public int NextId() => _nextId++;

        /// <summary>
        /// 写入用户
        /// </summary>
        /// <param name="user">用户</param>
        public void Add(FurionIdentityUser user) => _users[user.Id] = user;

        /// <inheritdoc />
        public Task<IdentityResult> CreateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
        {
            _users[user.Id] = user;
            return Task.FromResult(IdentityResult.Success);
        }

        /// <inheritdoc />
        public Task<IdentityResult> DeleteAsync(FurionIdentityUser user, CancellationToken cancellationToken)
        {
            _users.Remove(user.Id);
            return Task.FromResult(IdentityResult.Success);
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(int.TryParse(userId, out var id) && _users.TryGetValue(id, out var user) ? user : null);

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
            Task.FromResult(_users.Values.FirstOrDefault(user => string.Equals(Normalize(user.Username), normalizedUserName, StringComparison.Ordinal)));

        /// <inheritdoc />
        public Task<string?> GetNormalizedUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(Normalize(user.Username));

        /// <inheritdoc />
        public Task<string> GetUserIdAsync(FurionIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(user.Id.ToString(CultureInfo.InvariantCulture));

        /// <inheritdoc />
        public Task<string?> GetUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(user.Username);

        /// <inheritdoc />
        public Task SetNormalizedUserNameAsync(FurionIdentityUser user, string? normalizedName, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        /// <inheritdoc />
        public Task SetUserNameAsync(FurionIdentityUser user, string? userName, CancellationToken cancellationToken)
        {
            user.Username = userName ?? string.Empty;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<IdentityResult> UpdateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
        {
            _users[user.Id] = user;
            return Task.FromResult(IdentityResult.Success);
        }

        /// <inheritdoc />
        public Task<string?> GetPasswordHashAsync(FurionIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(user.PasswordHash);

        /// <inheritdoc />
        public Task<bool> HasPasswordAsync(FurionIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));

        /// <inheritdoc />
        public Task SetPasswordHashAsync(FurionIdentityUser user, string? passwordHash, CancellationToken cancellationToken)
        {
            user.PasswordHash = passwordHash ?? string.Empty;
            return Task.CompletedTask;
        }

        /// <summary>
        /// 与默认规范化器一致的用户名规范化
        /// </summary>
        /// <param name="userName">用户名</param>
        /// <returns>规范化用户名</returns>
        private static string Normalize(string userName) => userName.ToUpperInvariant();

        /// <inheritdoc />
        public Task<DateTimeOffset?> GetLockoutEndDateAsync(FurionIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(_lockoutEnds.TryGetValue(user.Id, out var end) ? end : null);

        /// <inheritdoc />
        public Task SetLockoutEndDateAsync(FurionIdentityUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
        {
            _lockoutEnds[user.Id] = lockoutEnd;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<int> IncrementAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken)
        {
            var count = (_accessFailedCounts.TryGetValue(user.Id, out var current) ? current : 0) + 1;
            _accessFailedCounts[user.Id] = count;
            return Task.FromResult(count);
        }

        /// <inheritdoc />
        public Task ResetAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken)
        {
            _accessFailedCounts[user.Id] = 0;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<int> GetAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken) =>
            Task.FromResult(_accessFailedCounts.TryGetValue(user.Id, out var count) ? count : 0);

        /// <inheritdoc />
        public Task<bool> GetLockoutEnabledAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult(true);

        /// <inheritdoc />
        public Task SetLockoutEnabledAsync(FurionIdentityUser user, bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// 记录调用次数的登录限流替身
    /// </summary>
    internal sealed class RecordingLoginThrottle : IFurionIdentityLoginThrottle
    {
        /// <summary>
        /// 是否处于锁定状态
        /// </summary>
        public bool Locked { get; set; }

        /// <summary>
        /// 登录失败次数
        /// </summary>
        public int FailureCount { get; private set; }

        /// <summary>
        /// 登录成功后的清零次数
        /// </summary>
        public int ResetCount { get; private set; }

        /// <summary>
        /// 锁定是否写审计
        /// </summary>
        public bool AuditLockouts { get; set; } = true;

        /// <inheritdoc />
        public bool ShouldAuditLockout(string username, string? clientAddress) => AuditLockouts;

        /// <inheritdoc />
        public Task<bool> IsLockedAsync(string username, string? clientAddress, CancellationToken cancellationToken = default) =>
            Task.FromResult(Locked);

        /// <inheritdoc />
        public Task RecordFailureAsync(string username, string? clientAddress, CancellationToken cancellationToken = default)
        {
            FailureCount++;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task ResetAsync(string username, CancellationToken cancellationToken = default)
        {
            ResetCount++;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// 令牌签发替身
    /// </summary>
    internal sealed class RecordingTokenIssuer : IFurionTokenIssuer
    {
        /// <summary>
        /// 签发结果，空表示签发失败
        /// </summary>
        public FurionTokenPair? Pair { get; set; } = new("access-token", "refresh-token", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddDays(7));

        /// <summary>
        /// 签发调用次数
        /// </summary>
        public int IssueCount { get; private set; }

        /// <summary>
        /// 最近一次签发的租户标识
        /// </summary>
        public string? LastTenantId { get; private set; }

        /// <inheritdoc />
        public Task<FurionTokenPair?> IssueAsync(string userId, string? tenantId = null, CancellationToken cancellationToken = default)
        {
            IssueCount++;
            LastTenantId = tenantId;
            return Task.FromResult(Pair);
        }

        /// <inheritdoc />
        public Task<FurionTokenPair?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) =>
            Task.FromResult<FurionTokenPair?>(null);
    }

    /// <summary>
    /// 固定环境名的宿主环境替身
    /// </summary>
    /// <param name="development">是否按开发环境命名</param>
    private sealed class FakeEnvironment(bool development) : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = development ? Environments.Development : Environments.Production;

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Identity.Tests";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = Path.GetTempPath();

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
