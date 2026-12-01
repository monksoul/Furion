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
    /// 验证同一账号三次持久锁定后预算耗尽
    /// </summary>
    [Test]
    public async Task HasBudget_AfterMaximumLockouts_ReturnsFalse()
    {
        var backoff = new FurionIdentityPersistentLockoutBackoff();
        var now = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);

        for (var index = 0; index < FurionIdentityPersistentLockoutBackoff.MaxPersistentLockoutsPerWindow; index++)
        {
            await Assert.That(backoff.HasBudget("FURION", now)).IsTrue();
            backoff.Record("FURION", now);
        }

        await Assert.That(backoff.HasBudget("FURION", now)).IsFalse();
        await Assert.That(backoff.HasBudget("OTHER", now)).IsTrue();
    }

    /// <summary>
    /// 验证退避窗口过期后预算恢复
    /// </summary>
    [Test]
    public async Task HasBudget_AfterWindowExpires_ReturnsTrue()
    {
        var backoff = new FurionIdentityPersistentLockoutBackoff();
        var now = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);
        for (var index = 0; index < FurionIdentityPersistentLockoutBackoff.MaxPersistentLockoutsPerWindow; index++)
        {
            backoff.Record("FURION", now);
        }

        var expired = now.AddHours(FurionIdentityPersistentLockoutBackoff.WindowHours).AddSeconds(1);
        await Assert.That(backoff.HasBudget("FURION", expired)).IsTrue();
    }

    /// <summary>
    /// 验证重置后预算恢复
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

        await Assert.That(backoff.HasBudget("FURION", now)).IsTrue();
    }
}
