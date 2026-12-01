// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Microsoft.Extensions.Time.Testing;
using System.Globalization;

namespace Furion.Identity.Tests;

/// <summary>
/// 账号级登录失败限流的测试
/// </summary>
/// <remarks>
/// 连续登录失败达到阈值后锁定账号。
/// 状态表写满时仍保留已生效的锁定，新账号的失败仍照常累计。
/// </remarks>
public sealed class FurionIdentityLoginThrottleTests
{
    /// <summary>
    /// 状态表条目上限，必须与被测实现一致
    /// </summary>
    private const int MaxTrackedAccounts = 10_000;

    /// <summary>
    /// 测试用客户端地址
    /// </summary>
    private const string Address = "203.0.113.7";

    /// <summary>
    /// 验证账号锁过期后仍保留有效的地址锁
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PurgeExpired_KeepsActiveAddressLock(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-02T00:00:00Z", CultureInfo.InvariantCulture));
        var throttle = new FurionIdentityLoginThrottle(clock);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("alice", Address, cancellationToken);
        }

        for (var attempt = 0; attempt < 15; attempt++)
        {
            await throttle.RecordFailureAsync("alice", "198.51.100." + attempt.ToString(CultureInfo.InvariantCulture), cancellationToken);
        }

        clock.Advance(TimeSpan.FromSeconds(31));
        for (var attempt = 0; attempt < 256; attempt++)
        {
            await throttle.RecordFailureAsync("filler-" + attempt.ToString(CultureInfo.InvariantCulture), "10.0.0.1", cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("alice", Address, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证连续失败达到阈值即锁定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_ReachesLimit_Locks(CancellationToken cancellationToken)
    {
        var throttle = new FurionIdentityLoginThrottle();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsTrue();
        await Assert.That(await throttle.IsLockedAsync("other", Address, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证用户名大小写与空白共用锁定计数
    /// </summary>
    /// <remarks>
    /// 限流键忽略大小写与首尾空白。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_UsernameVariant_SharesLockState(CancellationToken cancellationToken)
    {
        var throttle = new FurionIdentityLoginThrottle();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync(" Furion ", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsTrue();
        await Assert.That(await throttle.IsLockedAsync("FURION", Address, cancellationToken)).IsTrue();
        await throttle.ResetAsync("FuRiOn", cancellationToken);
        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证同一锁窗口只写一次锁定审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ShouldAuditLockout_RecordsOncePerLockWindow(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-02T00:00:00Z", CultureInfo.InvariantCulture));
        var throttle = new FurionIdentityLoginThrottle(clock);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsTrue();
        await Assert.That(throttle.ShouldAuditLockout("furion", Address)).IsTrue();
        await Assert.That(throttle.ShouldAuditLockout("furion", Address)).IsFalse();

        clock.Advance(TimeSpan.FromMinutes(6));
        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsFalse();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        }

        await Assert.That(throttle.ShouldAuditLockout("furion", Address)).IsTrue();
    }

    /// <summary>
    /// 验证成功后清除失败记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reset_ClearsFailures(CancellationToken cancellationToken)
    {
        var throttle = new FurionIdentityLoginThrottle();
        await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        await throttle.RecordFailureAsync("furion", Address, cancellationToken);

        await throttle.ResetAsync("furion", cancellationToken);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证锁定期满自动解除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Lock_ExpiresByClock(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-02T00:00:00Z", CultureInfo.InvariantCulture));
        var throttle = new FurionIdentityLoginThrottle(clock);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsTrue();
        clock.Advance(TimeSpan.FromMinutes(6));
        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证状态表满时不挤掉已生效的锁定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_TableFull_KeepsActiveLock(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-02T00:00:00Z", CultureInfo.InvariantCulture));
        var throttle = new FurionIdentityLoginThrottle(clock);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("victim", Address, cancellationToken);
        }

        for (var index = 0; index < MaxTrackedAccounts; index++)
        {
            await throttle.RecordFailureAsync("filler" + index.ToString(CultureInfo.InvariantCulture), Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("victim", Address, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证状态表满后新账号失败仍累计并锁定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_TableFull_StillCountsNewAccount(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-02T00:00:00Z", CultureInfo.InvariantCulture));
        var throttle = new FurionIdentityLoginThrottle(clock);
        for (var index = 0; index < MaxTrackedAccounts; index++)
        {
            await throttle.RecordFailureAsync("filler" + index.ToString(CultureInfo.InvariantCulture), Address, cancellationToken);
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("late", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("late", Address, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证锁定生效后继续失败不会把锁定清掉
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_AfterLock_KeepsLock(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-02T00:00:00Z", CultureInfo.InvariantCulture));
        var throttle = new FurionIdentityLoginThrottle(clock);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsTrue();

        for (var attempt = 0; attempt < 20; attempt++)
        {
            await throttle.RecordFailureAsync("furion", Address, cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsTrue();
        clock.Advance(TimeSpan.FromMinutes(6));
        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证并发失败同时打到锁定时仍保持锁定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_ConcurrentCallers_KeepLock(CancellationToken cancellationToken)
    {
        var throttle = new FurionIdentityLoginThrottle();
        var attempts = Enumerable.Range(0, 32)
            .Select(_ => Task.Run(() => throttle.RecordFailureAsync("furion", Address, cancellationToken), cancellationToken));

        await Task.WhenAll(attempts);

        await Assert.That(await throttle.IsLockedAsync("furion", Address, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证锁定只对失败来源地址生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_ReachesLimit_LocksOnlyThatAddress(CancellationToken cancellationToken)
    {
        var throttle = new FurionIdentityLoginThrottle();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await throttle.RecordFailureAsync("furion", "198.51.100.10", cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", "198.51.100.10", cancellationToken)).IsTrue();
        await Assert.That(await throttle.IsLockedAsync("furion", "198.51.100.11", cancellationToken)).IsFalse();
        await Assert.That(await throttle.IsLockedAsync("furion", null, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证跨地址的大量失败只短暂锁定账号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RecordFailure_ManyAddresses_LocksAccountBriefly(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-02T00:00:00Z", CultureInfo.InvariantCulture));
        var throttle = new FurionIdentityLoginThrottle(clock);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await throttle.RecordFailureAsync("furion", "198.51.100." + attempt.ToString(CultureInfo.InvariantCulture), cancellationToken);
        }

        await Assert.That(await throttle.IsLockedAsync("furion", "203.0.113.200", cancellationToken)).IsTrue();
        clock.Advance(TimeSpan.FromSeconds(31));
        await Assert.That(await throttle.IsLockedAsync("furion", "203.0.113.200", cancellationToken)).IsFalse();
    }
}
