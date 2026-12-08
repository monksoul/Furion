// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.RateLimiting;
using Microsoft.Extensions.Time.Testing;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 客户端 IP 限流器清理方向的测试
/// </summary>
/// <remarks>
/// 达到跟踪上界需要淘汰时，先淘汰最久未出现的客户端。
/// </remarks>
public sealed class FurionIpRateLimiterTests
{
    /// <summary>
    /// 验证清理淘汰最旧空闲客户端而不是最新客户端
    /// </summary>
    [Test]
    public async Task Sweep_EvictsOldestIdleClient_NotNewest()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.1") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, clock, maxTrackedClients: 10, sweepBudget: 10);

        using (var oldest = limiter.AttemptAcquire())
        {
            await Assert.That(oldest.IsAcquired).IsTrue();
        }

        clock.Advance(TimeSpan.FromSeconds(20));
        accessor.HttpContext = Context("203.0.113.2");
        using (var newest = limiter.AttemptAcquire())
        {
            await Assert.That(newest.IsAcquired).IsTrue();
        }

        clock.Advance(TimeSpan.FromSeconds(70));
        var removed = limiter.SweepToCapacity(clock.GetUtcNow().UtcTicks, targetCount: 1);

        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(limiter.TrackedClients.Contains(IPAddress.Parse("203.0.113.2"))).IsTrue()
            .Because("the most recently seen client must survive when the sweep evicts the oldest idle client.");
        await Assert.That(limiter.TrackedClients.Contains(IPAddress.Parse("203.0.113.1"))).IsFalse()
            .Because("the oldest idle client must be evicted first.");
    }

    /// <summary>
    /// 生成带客户端地址的 HTTP 上下文
    /// </summary>
    /// <param name="address">客户端地址</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext Context(string address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return context;
    }
}
