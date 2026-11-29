// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.RateLimiting;
using Microsoft.Extensions.Time.Testing;
using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;

namespace Furion.Tests;

/// <summary>
/// 客户端 IP 限流器测试
/// </summary>
/// <remarks>
/// 不同客户端 IP 各自计数，互不占用额度。
/// 跟踪的客户端数量有上界，达上界后新地址共用溢出额度桶，窗口到期后额度恢复。
/// 过期计数每窗口至多清理一次，单次清理只遍历计数表一遍。
/// </remarks>
public sealed class FurionRateLimiterBoundsTests
{
    /// <summary>
    /// 验证不同客户端 IP 的额度互相独立
    /// </summary>
    [Test]
    public async Task AttemptAcquire_DifferentAddresses_HaveIndependentQuotas()
    {
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.7") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor);

        using var first = limiter.AttemptAcquire();
        await Assert.That(first.IsAcquired).IsTrue();

        accessor.HttpContext = Context("203.0.113.7");
        using var rejected = limiter.AttemptAcquire();
        await Assert.That(rejected.IsAcquired).IsFalse();

        accessor.HttpContext = Context("203.0.113.8");
        using var other = limiter.AttemptAcquire();
        await Assert.That(other.IsAcquired).IsTrue();
    }

    /// <summary>
    /// 验证缺少客户端地址时共用一个额度
    /// </summary>
    [Test]
    public async Task AttemptAcquire_MissingAddress_SharesOneQuota()
    {
        var accessor = new HttpContextAccessor { HttpContext = Context(null) };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor);

        using var first = limiter.AttemptAcquire();
        await Assert.That(first.IsAcquired).IsTrue();

        accessor.HttpContext = Context(null);
        using var rejected = limiter.AttemptAcquire();
        await Assert.That(rejected.IsAcquired).IsFalse();
    }

    /// <summary>
    /// 验证同一窗口内大量新客户端只触发一次全量清理
    /// </summary>
    /// <remarks>
    /// 清理是全表扫描，若每次越界请求都清理，攻击者用大量源地址即可放大 CPU 消耗。
    /// </remarks>
    [Test]
    public async Task AttemptAcquire_ManyNewAddressesSameWindow_SweepsOncePerWindow()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var accessor = new HttpContextAccessor { HttpContext = Context("198.51.100.1") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, clock, maxTrackedClients: 2);

        for (var index = 1; index <= 30; index++)
        {
            accessor.HttpContext = Context("198.51.100." + index.ToString(CultureInfo.InvariantCulture));
            using var lease = limiter.AttemptAcquire();
        }

        var firstRound = limiter.SweepCount;
        await Assert.That(firstRound).IsLessThanOrEqualTo(1);

        clock.Advance(TimeSpan.FromMinutes(1));
        accessor.HttpContext = Context("198.51.101.1");
        using var next = limiter.AttemptAcquire();

        await Assert.That(limiter.SweepCount).IsGreaterThan(firstRound);
    }

    /// <summary>
    /// 验证跟踪的客户端数量不超过上界且达上界后新地址共用溢出额度桶
    /// </summary>
    /// <remarks>
    /// 跟踪数量达到上界后不淘汰仍在窗口内的地址，新地址改用一个共享溢出的计数桶。
    /// 共享桶只提供一份窗口额度，因此 10 个新地址里前两个各拿到自己的额度，第三个用掉共享额度，其余被拒。
    /// </remarks>
    [Test]
    public async Task AttemptAcquire_ManyAddresses_StaysWithinTrackedClientLimit()
    {
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.1") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, maxTrackedClients: 2);

        var acquiredCount = 0;
        for (var index = 1; index <= 10; index++)
        {
            accessor.HttpContext = Context("203.0.113." + index.ToString(CultureInfo.InvariantCulture));
            using var lease = limiter.AttemptAcquire();
            if (lease.IsAcquired)
            {
                acquiredCount++;
            }
        }

        await Assert.That(limiter.TrackedClientCount).IsBetween(1, 2);
        await Assert.That(acquiredCount).IsEqualTo(3);
    }

    /// <summary>
    /// 验证拒绝租约带建议重试时长
    /// </summary>
    [Test]
    public async Task AttemptAcquire_Rejected_ReportsRetryAfter()
    {
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.7") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor);

        using var first = limiter.AttemptAcquire();
        await Assert.That(first.IsAcquired).IsTrue();

        using var rejected = limiter.AttemptAcquire();
        await Assert.That(rejected.IsAcquired).IsFalse();
        await Assert.That(rejected.TryGetMetadata(MetadataName.RetryAfter.Name, out var metadata)).IsTrue();
        await Assert.That(metadata).IsTypeOf<TimeSpan>();
        await Assert.That((TimeSpan)metadata! > TimeSpan.Zero).IsTrue();
    }

    /// <summary>
    /// 验证窗口到期后额度恢复
    /// </summary>
    [Test]
    public async Task AttemptAcquire_WindowElapsed_QuotaRestored()
    {
        var timeProvider = new FakeTimeProvider();
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.7") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, timeProvider);

        using var first = limiter.AttemptAcquire();
        await Assert.That(first.IsAcquired).IsTrue();

        using var rejected = limiter.AttemptAcquire();
        await Assert.That(rejected.IsAcquired).IsFalse();

        timeProvider.Advance(TimeSpan.FromSeconds(61));

        using var restored = limiter.AttemptAcquire();
        await Assert.That(restored.IsAcquired).IsTrue();
    }

    /// <summary>
    /// 验证达上界时清扫只遍历计数表一遍并按目标数量批量删除
    /// </summary>
    /// <remarks>
    /// 旧实现每删一条都整表找最旧项，删除 800 条需要 801 次整表遍历。
    /// 用例用内部计数断言单遍遍历，不使用计时墙。
    /// </remarks>
    [Test]
    public async Task Sweep_AtCap_StaysLinearAndBounded()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var accessor = new HttpContextAccessor { HttpContext = Context("198.18.0.1") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, clock, maxTrackedClients: 2000);

        for (var index = 1; index <= 2000; index++)
        {
            accessor.HttpContext = Context("198.18." + (index / 256).ToString(CultureInfo.InvariantCulture) + "." + (index % 256).ToString(CultureInfo.InvariantCulture));
            using var lease = limiter.AttemptAcquire();
        }

        await Assert.That(limiter.TrackedClientCount).IsEqualTo(2000);

        clock.Advance(TimeSpan.FromMinutes(1));
        var removed = limiter.SweepToCapacity(clock.GetUtcNow().UtcTicks, targetCount: 1200);

        await Assert.That(removed).IsEqualTo(800);
        await Assert.That(limiter.LastSweepRemovedCount).IsEqualTo(800);
        await Assert.That(limiter.LastSweepScanPasses).IsEqualTo(1);
        await Assert.That(limiter.TrackedClientCount).IsEqualTo(1200);
    }

    /// <summary>
    /// 验证单次清理的淘汰条数受清理预算限制
    /// </summary>
    [Test]
    public async Task Sweep_DeletedCountHonorsBudget()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.1") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, clock, maxTrackedClients: 10, sweepBudget: 3);

        for (var index = 1; index <= 10; index++)
        {
            accessor.HttpContext = Context("203.0.113." + index.ToString(CultureInfo.InvariantCulture));
            using var lease = limiter.AttemptAcquire();
        }

        await Assert.That(limiter.TrackedClientCount).IsEqualTo(10);

        clock.Advance(TimeSpan.FromMinutes(1));
        var removed = limiter.SweepToCapacity(clock.GetUtcNow().UtcTicks, targetCount: 1);

        await Assert.That(removed).IsEqualTo(3);
        await Assert.That(limiter.LastSweepRemovedCount).IsEqualTo(3);
        await Assert.That(limiter.TrackedClientCount).IsEqualTo(7);
    }

    /// <summary>
    /// 验证达上界时淘汰不重置仍在窗口内的客户端窗口与配额
    /// </summary>
    /// <remarks>
    /// 旧实现达上界后删除最旧客户端，该地址下一次请求拿到全新窗口，等于换地址刷额度。
    /// 新实现让新地址走共享溢出桶，已有客户端的窗口与剩余配额不受影响。
    /// </remarks>
    [Test]
    public async Task EvictingAtCapacity_DoesNotResetAnActiveClientWindow()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.21") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, clock, maxTrackedClients: 1);

        using var first = limiter.AttemptAcquire();
        await Assert.That(first.IsAcquired).IsTrue();

        using var rejected = limiter.AttemptAcquire();
        await Assert.That(rejected.IsAcquired).IsFalse();

        clock.Advance(TimeSpan.FromSeconds(30));

        accessor.HttpContext = Context("203.0.113.22");
        using var newcomer = limiter.AttemptAcquire();
        await Assert.That(newcomer.IsAcquired).IsTrue();

        accessor.HttpContext = Context("203.0.113.21");
        using var stillLimited = limiter.AttemptAcquire();
        await Assert.That(limiter.TrackedClientCount).IsEqualTo(1);
        await Assert.That(stillLimited.IsAcquired).IsFalse();
        await Assert.That(stillLimited.TryGetMetadata(MetadataName.RetryAfter.Name, out var retryAfter)).IsTrue();
        await Assert.That(retryAfter).IsTypeOf<TimeSpan>();
        await Assert.That((TimeSpan)retryAfter! > TimeSpan.Zero).IsTrue();
    }

    /// <summary>
    /// 验证达上界的新客户端共用溢出额度桶且不挤掉已跟踪客户端
    /// </summary>
    /// <remarks>
    /// 共享桶只在一份窗口额度内放行，第二次请求即被拒，已跟踪客户端窗口不被重置。
    /// </remarks>
    [Test]
    public async Task NewClientAtCapacity_UsesOverflowBucket()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var accessor = new HttpContextAccessor { HttpContext = Context("203.0.113.31") };
        var limiter = new FurionIpRateLimiter(1, TimeSpan.FromMinutes(1), accessor, clock, maxTrackedClients: 1);

        using var first = limiter.AttemptAcquire();
        await Assert.That(first.IsAcquired).IsTrue();

        using var second = limiter.AttemptAcquire();
        await Assert.That(second.IsAcquired).IsFalse();

        clock.Advance(TimeSpan.FromSeconds(10));

        accessor.HttpContext = Context("203.0.113.32");
        using var newcomerFirst = limiter.AttemptAcquire();
        await Assert.That(newcomerFirst.IsAcquired).IsTrue();

        using var newcomerSecond = limiter.AttemptAcquire();
        await Assert.That(newcomerSecond.IsAcquired).IsFalse();

        accessor.HttpContext = Context("203.0.113.31");
        using var trackedAfterNewcomer = limiter.AttemptAcquire();
        await Assert.That(limiter.TrackedClientCount).IsEqualTo(1);
        await Assert.That(trackedAfterNewcomer.IsAcquired).IsFalse();
        await Assert.That(trackedAfterNewcomer.TryGetMetadata(MetadataName.RetryAfter.Name, out var retryAfter)).IsTrue();
        await Assert.That((TimeSpan)retryAfter! > TimeSpan.Zero).IsTrue();
    }

    /// <summary>
    /// 验证并发请求与清理交错时不越上界、不抛异常且不死锁
    /// </summary>
    /// <remarks>
    /// 8 个线程持续请求并各自推进窗口时钟触发清理。
    /// 用例用有界数量的迭代代替计时墙，30 秒看门狗只用于发现死锁。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentRequests_WithSweeps_StayBounded(CancellationToken cancellationToken)
    {
        const int maxTrackedClients = 64;
        const int workerCount = 8;
        const int addressesPerWorker = 48;
        const int iterationsPerWorker = 20_000;
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var accessor = new HttpContextAccessor();
        var limiter = new FurionIpRateLimiter(2, TimeSpan.FromSeconds(5), accessor, clock, maxTrackedClients: maxTrackedClients, sweepBudget: 16);
        var maxObserved = 0;
        var workers = new Task[workerCount];
        for (var worker = 0; worker < workerCount; worker++)
        {
            var workerIndex = worker;
            workers[worker] = Task.Run(() =>
            {
                var contexts = new DefaultHttpContext[addressesPerWorker];
                for (var slot = 0; slot < contexts.Length; slot++)
                {
                    contexts[slot] = Context("198.19." + workerIndex.ToString(CultureInfo.InvariantCulture) + "." + (slot + 1).ToString(CultureInfo.InvariantCulture));
                }

                for (var iteration = 0; iteration < iterationsPerWorker; iteration++)
                {
                    accessor.HttpContext = contexts[iteration % contexts.Length];
                    using var lease = limiter.AttemptAcquire();
                    if (iteration % 200 == 0)
                    {
                        clock.Advance(TimeSpan.FromSeconds(5));
                    }

                    if (iteration % 100 == 0)
                    {
                        var observed = limiter.TrackedClientCount;
                        var current = Volatile.Read(ref maxObserved);
                        while (observed > current)
                        {
                            var replaced = Interlocked.CompareExchange(ref maxObserved, observed, current);
                            if (replaced == current)
                            {
                                break;
                            }

                            current = replaced;
                        }
                    }
                }
            }, cancellationToken);
        }

        await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await Assert.That(maxObserved).IsGreaterThan(0);
        await Assert.That(maxObserved).IsLessThanOrEqualTo(maxTrackedClients + workerCount);
        await Assert.That(limiter.TrackedClientCount).IsLessThanOrEqualTo(maxTrackedClients + workerCount);
        await Assert.That(limiter.SweepCount).IsGreaterThanOrEqualTo(8);
    }

    /// <summary>
    /// 验证两个新增限流上界选项拒绝非正数
    /// </summary>
    [Test]
    public async Task IpRateLimitBoundsOptions_Validate_RejectsNonPositiveValues()
    {
        var zeroMax = new FurionRequestSecurityOptions { IpRateLimitMaxTrackedClients = 0 };
        await Assert.That((await Assert.That(() => zeroMax.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!.ParamName).IsEqualTo("IpRateLimitMaxTrackedClients");

        var zeroBudget = new FurionRequestSecurityOptions { IpRateLimitSweepBudget = 0 };
        await Assert.That((await Assert.That(() => zeroBudget.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!.ParamName).IsEqualTo("IpRateLimitSweepBudget");

        var defaults = new FurionRequestSecurityOptions();
        defaults.Validate();
    }

    /// <summary>
    /// 构造带客户端地址的 HTTP 上下文
    /// </summary>
    /// <param name="address">客户端地址，空表示没有地址</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext Context(string? address)
    {
        var context = new DefaultHttpContext();
        if (address is not null)
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        }

        return context;
    }
}
