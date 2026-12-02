// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份账号持久锁定退避记录测试
/// </summary>
public sealed class FurionIdentityPersistentLockoutBackoffTests
{
    /// <summary>
    /// 验证同一账号记录达到预算后计数等于记录次数
    /// </summary>
    [Test]
    public async Task CountWithin_AfterMaximumLockouts_ReturnsRecordedCount()
    {
        var backoff = new FurionIdentityPersistentLockoutBackoff();
        var now = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);

        for (var index = 0; index < FurionIdentityPersistentLockoutBackoff.MaxPersistentLockoutsPerWindow; index++)
        {
            backoff.Record("FURION", now);
        }

        await Assert.That(backoff.CountWithin("FURION", now)).IsEqualTo(FurionIdentityPersistentLockoutBackoff.MaxPersistentLockoutsPerWindow);
        await Assert.That(backoff.CountWithin("OTHER", now)).IsEqualTo(0);
    }

    /// <summary>
    /// 验证退避窗口过期后计数归零
    /// </summary>
    [Test]
    public async Task CountWithin_AfterWindowExpires_ReturnsZero()
    {
        var backoff = new FurionIdentityPersistentLockoutBackoff();
        var now = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);
        for (var index = 0; index < FurionIdentityPersistentLockoutBackoff.MaxPersistentLockoutsPerWindow; index++)
        {
            backoff.Record("FURION", now);
        }

        var expired = now.AddHours(FurionIdentityPersistentLockoutBackoff.WindowHours).AddSeconds(1);
        await Assert.That(backoff.CountWithin("FURION", expired)).IsEqualTo(0);
    }

    /// <summary>
    /// 验证重置后计数归零
    /// </summary>
    [Test]
    public async Task Reset_ClearsRecordedLockouts()
    {
        var backoff = new FurionIdentityPersistentLockoutBackoff();
        var now = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);
        for (var index = 0; index < FurionIdentityPersistentLockoutBackoff.MaxPersistentLockoutsPerWindow; index++)
        {
            backoff.Record("FURION", now);
        }

        backoff.Reset();

        await Assert.That(backoff.CountWithin("FURION", now)).IsEqualTo(0);
    }

    /// <summary>
    /// 验证记录大量账号时退避表有界并淘汰最久未记录的账号
    /// </summary>
    [Test]
    public async Task Record_TableFull_EvictsTrackedAccounts()
    {
        var backoff = new FurionIdentityPersistentLockoutBackoff();
        var now = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);
        var total = FurionIdentityPersistentLockoutBackoff.MaxTrackedAccounts * 2;

        for (var index = 0; index < total; index++)
        {
            backoff.Record("USER" + index, now);
        }

        await Assert.That(backoff.TrackedCount).IsLessThanOrEqualTo(FurionIdentityPersistentLockoutBackoff.MaxTrackedAccounts)
            .Because("the per-account backoff table must stay bounded under a username flood.");
        await Assert.That(backoff.CountWithin("USER0", now)).IsEqualTo(0)
            .Because("an account flood must evict the least recently recorded account once the table is full.");
        await Assert.That(backoff.CountWithin("USER" + (total - 1), now)).IsEqualTo(1);
    }
}
