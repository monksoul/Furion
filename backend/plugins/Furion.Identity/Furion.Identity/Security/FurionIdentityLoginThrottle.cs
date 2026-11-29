// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace Furion.Identity.Security;

/// <summary>
/// 登录失败限流的默认进程内实现
/// </summary>
/// <remarks>
/// 同一用户名与地址连续失败 5 次锁定 5 分钟，跨地址累计 20 次锁定账号 30 秒。
/// 计数在进程内存里，重启或状态被淘汰后归零，多副本部署不共享。
/// 需要跨实例共享锁定状态时由宿主替换 <see cref="IFurionIdentityLoginThrottle" /> 的注册实现。
/// </remarks>
internal sealed class FurionIdentityLoginThrottle : IFurionIdentityLoginThrottle
{
    /// <summary>
    /// 同一用户名与地址触发锁定的失败次数
    /// </summary>
    private const int PairFailureLimit = 5;

    /// <summary>
    /// 同一用户名与地址的锁定时长
    /// </summary>
    private static readonly TimeSpan s_pairLockDuration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 同一用户名跨地址触发短暂锁定的失败次数
    /// </summary>
    private const int AccountFailureLimit = 20;

    /// <summary>
    /// 同一用户名跨地址的锁定时长
    /// </summary>
    private static readonly TimeSpan s_accountLockDuration = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 未锁定失败计数的保留时长
    /// </summary>
    /// <remarks>
    /// 超过保留时长没有新失败的记录按闲置清理。
    /// </remarks>
    private static readonly TimeSpan s_failureWindow = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 单用户状态里保留的地址数量上限
    /// </summary>
    private const int MaxTrackedAddressesPerUser = 64;

    /// <summary>
    /// 用户状态表条目上限
    /// </summary>
    private const int MaxTrackedAccounts = 10000;

    /// <summary>
    /// 每记录多少次失败清扫一次过期状态
    /// </summary>
    private const int PurgeInterval = 256;

    /// <summary>
    /// 地址缺失时使用的占位地址
    /// </summary>
    private const string UnknownAddress = "unknown";

    /// <summary>
    /// 距上次清扫的失败记录数
    /// </summary>
    private int _recordsSincePurge;

    /// <summary>
    /// 用户状态表
    /// </summary>
    private readonly ConcurrentDictionary<string, State> _states = new(StringComparer.Ordinal);

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 创建登录失败限流
    /// </summary>
    /// <param name="timeProvider">时间提供器，空时使用系统时钟，默认空</param>
    public FurionIdentityLoginThrottle(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户名为空或只含空白时抛出</exception>
    public Task<bool> IsLockedAsync(string username, string? clientAddress, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        username = NormalizeUsername(username);
        var now = _timeProvider.GetUtcNow();
        if (!_states.TryGetValue(username, out var state))
        {
            return Task.FromResult(false);
        }

        if (state.AccountLockedUntil is { } accountLockedUntil && accountLockedUntil > now)
        {
            return Task.FromResult(true);
        }

        return Task.FromResult(
            state.Addresses.TryGetValue(Normalize(clientAddress), out var address)
            && address.LockedUntil is { } pairLockedUntil
            && pairLockedUntil > now);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 状态表满时淘汰最久没有动静的用户，本次失败仍然记账。
    /// 地址记录仍在锁定有效期内时只刷新最后活动时刻，不重置锁定。
    /// </remarks>
    /// <exception cref="ArgumentNullException">用户名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户名为空或只含空白时抛出</exception>
    public Task RecordFailureAsync(string username, string? clientAddress, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        username = NormalizeUsername(username);
        var now = _timeProvider.GetUtcNow();
        if (Interlocked.Increment(ref _recordsSincePurge) >= PurgeInterval)
        {
            Interlocked.Exchange(ref _recordsSincePurge, 0);
            PurgeExpired(now);
        }

        if (_states.Count >= MaxTrackedAccounts && !_states.ContainsKey(username))
        {
            MaintainCapacity(now);
        }

        var address = Normalize(clientAddress);
        _states.AddOrUpdate(
            username,
            _ => CountFailure(State.Empty(now), address, now),
            (_, current) => CountFailure(current, address, now));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户名为空或只含空白时抛出</exception>
    public Task ResetAsync(string username, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        _states.TryRemove(NormalizeUsername(username), out _);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 判断本次锁定命中是否需要写审计
    /// </summary>
    /// <remarks>
    /// 同一锁窗口内同一用户名只记录一次。
    /// 用户条目被淘汰或锁已到期时返回真。
    /// </remarks>
    /// <param name="username">用户名</param>
    /// <param name="clientAddress">客户端地址，未知时为空</param>
    /// <returns>需要写审计时返回真</returns>
    internal bool ShouldAuditLockout(string username, string? clientAddress)
    {
        username = NormalizeUsername(username);
        if (!_states.TryGetValue(username, out var state))
        {
            return true;
        }

        if (state.LockoutAudited)
        {
            return false;
        }

        if (state.AccountLockedUntil is null
            && (!state.Addresses.TryGetValue(Normalize(clientAddress), out var address) || address.LockedUntil is null))
        {
            return true;
        }

        return _states.TryUpdate(username, state with { LockoutAudited = true }, state);
    }

    /// <summary>
    /// 在一条用户状态上累计一次失败
    /// </summary>
    /// <param name="current">当前状态</param>
    /// <param name="address">规范化后的客户端地址</param>
    /// <param name="now">当前时刻</param>
    /// <returns>累计后的状态</returns>
    private static State CountFailure(State current, string address, DateTimeOffset now)
    {
        var addresses = current.Addresses;
        if (!addresses.TryGetValue(address, out var pair))
        {
            if (addresses.Count >= MaxTrackedAddressesPerUser)
            {
                addresses = DropLeastRecentAddress(addresses, now);
            }

            pair = new AddressState(1, null, now);
            addresses = addresses.SetItem(address, pair);
        }
        else
        {
            pair = pair.LockedUntil is { } lockedUntil && lockedUntil > now
                ? pair with { LastSeenUtc = now }
                : pair.Failures + 1 >= PairFailureLimit
                    ? new AddressState(0, now.Add(s_pairLockDuration), now)
                    : pair with { Failures = pair.Failures + 1, LastSeenUtc = now };
            addresses = addresses.SetItem(address, pair);
        }

        var accountFailures = current.AccountFailures + 1;
        var accountLockedUntil = current.AccountLockedUntil;
        if (accountFailures >= AccountFailureLimit)
        {
            accountFailures = 0;
            accountLockedUntil = now.Add(s_accountLockDuration);
        }

        return current with
        {
            Addresses = addresses,
            AccountFailures = accountFailures,
            AccountLockedUntil = accountLockedUntil,
            LastSeenUtc = now,
            LockoutAudited = false
        };
    }

    /// <summary>
    /// 丢弃最久未活动且未锁定的地址记录
    /// </summary>
    /// <param name="addresses">地址表</param>
    /// <param name="now">当前时刻</param>
    /// <returns>丢弃后的地址表</returns>
    private static ImmutableDictionary<string, AddressState> DropLeastRecentAddress(ImmutableDictionary<string, AddressState> addresses, DateTimeOffset now)
    {
        string? victim = null;
        var oldest = DateTimeOffset.MaxValue;
        foreach (var pair in addresses)
        {
            var isLocked = pair.Value.LockedUntil is { } lockedUntil && lockedUntil > now;
            if (isLocked)
            {
                continue;
            }

            if (pair.Value.LastSeenUtc < oldest)
            {
                oldest = pair.Value.LastSeenUtc;
                victim = pair.Key;
            }
        }

        return victim is null ? addresses : addresses.Remove(victim);
    }

    /// <summary>
    /// 规范化客户端地址
    /// </summary>
    /// <param name="clientAddress">客户端地址，未知时为空</param>
    /// <returns>规范化后的地址</returns>
    private static string Normalize(string? clientAddress)
        => string.IsNullOrWhiteSpace(clientAddress) ? UnknownAddress : clientAddress.Trim();

    /// <summary>
    /// 规范化用户名
    /// </summary>
    /// <remarks>
    /// 账号在身份库里按大小写不敏感匹配，限流键必须同口径。
    /// 否则换个大小写或加个空格就能绕过同一个账号的锁定计数。
    /// </remarks>
    /// <param name="username">用户名</param>
    /// <returns>去空白并转大写后的用户名</returns>
    private static string NormalizeUsername(string username) => username.Trim().ToUpperInvariant();

    /// <summary>
    /// 清理账号锁定已过期或已闲置的用户状态
    /// </summary>
    /// <param name="now">当前时刻</param>
    private void PurgeExpired(DateTimeOffset now)
    {
        foreach (var pair in _states)
        {
            var state = pair.Value;
            var addressLocked = state.Addresses.Values.Any(address => address.LockedUntil is { } lockedUntil && lockedUntil > now);
            var accountExpired = state.AccountLockedUntil is { } accountLockedUntil && accountLockedUntil <= now;
            var idle = state.LastSeenUtc + s_failureWindow <= now;
            if ((accountExpired || idle) && !addressLocked)
            {
                _states.TryRemove(pair.Key, out _);
            }
        }
    }

    /// <summary>
    /// 把状态表压回容量上限内
    /// </summary>
    /// <param name="now">当前时刻</param>
    private void MaintainCapacity(DateTimeOffset now)
    {
        string? unlocked = null;
        var oldestUnlocked = DateTimeOffset.MaxValue;
        string? locked = null;
        var oldestLocked = DateTimeOffset.MaxValue;
        var reclaimed = false;
        foreach (var pair in _states)
        {
            var state = pair.Value;
            var addressLocked = state.Addresses.Values.Any(address => address.LockedUntil is { } lockedUntil && lockedUntil > now);
            var isLocked = addressLocked || (state.AccountLockedUntil is { } accountLockedUntil && accountLockedUntil > now);
            var expired = !addressLocked && state.AccountLockedUntil is { } expiredUntil && expiredUntil <= now;
            var idle = !addressLocked && state.LastSeenUtc + s_failureWindow <= now;
            if (expired || idle)
            {
                reclaimed |= _states.TryRemove(pair.Key, out _);
                continue;
            }

            if (isLocked)
            {
                if (state.LastSeenUtc < oldestLocked)
                {
                    oldestLocked = state.LastSeenUtc;
                    locked = pair.Key;
                }
            }
            else if (state.LastSeenUtc < oldestUnlocked)
            {
                oldestUnlocked = state.LastSeenUtc;
                unlocked = pair.Key;
            }
        }

        if (reclaimed)
        {
            return;
        }

        var victim = unlocked ?? locked;
        if (victim is not null)
        {
            _states.TryRemove(victim, out _);
        }
    }

    /// <summary>
    /// 用户状态
    /// </summary>
    /// <remarks>
    /// 锁定到期或超过保留时长没有新失败时条目会被清理。
    /// </remarks>
    /// <param name="Addresses">按地址分组的失败记录</param>
    /// <param name="AccountFailures">跨地址累计的失败次数</param>
    /// <param name="AccountLockedUntil">账号级锁定截止时刻，未锁定时为空</param>
    /// <param name="LastSeenUtc">最后一次失败时刻</param>
    /// <param name="LockoutAudited">本次锁窗口是否已写过审计，默认假</param>
    private sealed record State(
        ImmutableDictionary<string, AddressState> Addresses,
        int AccountFailures,
        DateTimeOffset? AccountLockedUntil,
        DateTimeOffset LastSeenUtc,
        bool LockoutAudited = false)
    {
        /// <summary>
        /// 创建空状态
        /// </summary>
        /// <param name="now">当前时刻</param>
        /// <returns>空状态</returns>
        public static State Empty(DateTimeOffset now)
            => new(ImmutableDictionary.Create<string, AddressState>(StringComparer.Ordinal), 0, null, now);
    }

    /// <summary>
    /// 单个地址的失败记录
    /// </summary>
    /// <param name="Failures">失败次数，锁定后归零</param>
    /// <param name="LockedUntil">锁定截止时刻，未锁定时为空</param>
    /// <param name="LastSeenUtc">最后一次失败时刻</param>
    private sealed record AddressState(int Failures, DateTimeOffset? LockedUntil, DateTimeOffset LastSeenUtc);
}
