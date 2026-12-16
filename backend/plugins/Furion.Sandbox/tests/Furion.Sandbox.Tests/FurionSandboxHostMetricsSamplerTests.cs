// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.HostMonitoring;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主资源采样器测试
/// </summary>
/// <remarks>
/// 覆盖 CPU 差值计算、趋势容量、探针失败降级与定时采样。
/// </remarks>
public sealed class FurionSandboxHostMetricsSamplerTests
{
    /// <summary>
    /// 验证首次采样只有内存与磁盘读数，CPU 使用率为空
    /// </summary>
    [Test]
    public async Task SampleOnce_FirstSampleHasNullCpuAndComputesMemory()
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var time = new FakeTimeProvider(start);
        var probe = new FurionSandboxHostTestProbe
        {
            CpuTimes = new FurionSandboxHostCpuTimes(1000, 800),
            Memory = new FurionSandboxHostMemoryReading(16L * 1024 * 1024 * 1024, 4L * 1024 * 1024 * 1024),
            ProcessCount = 371,
            Disks = [new FurionSandboxHostDiskReading("C:", "C:\\", "NTFS", "Fixed", 1000, 250)]
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);

        var sample = sampler.SampleOnce();

        await Assert.That(sample.CpuUsagePercent).IsNull();
        await Assert.That(sample.TotalMemoryBytes).IsEqualTo(16L * 1024 * 1024 * 1024);
        await Assert.That(sample.AvailableMemoryBytes).IsEqualTo(4L * 1024 * 1024 * 1024);
        await Assert.That(sample.UsedMemoryBytes).IsEqualTo(12L * 1024 * 1024 * 1024);
        await Assert.That(sample.MemoryUsagePercent).IsEqualTo(75d);
        await Assert.That(sample.ProcessCount).IsEqualTo(371);
        await Assert.That(sample.ProcessCpuUsagePercent).IsNull();
        await Assert.That(sample.ProcessWorkingSetBytes).IsNull();
        await Assert.That(sample.Disks.Count).IsEqualTo(1);
        await Assert.That(sample.SampledAtUtc).IsEqualTo(start);
    }

    /// <summary>
    /// 验证磁盘读数在十秒内复用缓存并在到期后刷新
    /// </summary>
    [Test]
    public async Task SampleOnce_CachesDisksForTenSeconds()
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var time = new FakeTimeProvider(start);
        var firstDisk = new FurionSandboxHostDiskReading("C:", "C:\\", "NTFS", "Fixed", 1000, 500);
        var secondDisk = new FurionSandboxHostDiskReading("D:", "D:\\", "NTFS", "Fixed", 2000, 1500);
        var probe = new FurionSandboxHostTestProbe { Disks = [firstDisk] };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);

        var first = sampler.SampleOnce();
        time.Advance(TimeSpan.FromSeconds(2));
        probe.Disks = [secondDisk];
        var second = sampler.SampleOnce();
        time.Advance(TimeSpan.FromSeconds(9));
        var third = sampler.SampleOnce();

        await Assert.That(probe.DiskReads).IsEqualTo(2);
        await Assert.That(first.Disks[0].Name).IsEqualTo("C:");
        await Assert.That(second.Disks[0].Name).IsEqualTo("C:");
        await Assert.That(third.Disks[0].Name).IsEqualTo("D:");
    }

    /// <summary>
    /// 验证第二次采样按累计时间片差值计算 CPU 使用率
    /// </summary>
    [Test]
    public async Task SampleOnce_SecondSampleComputesCpuDelta()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var probe = new FurionSandboxHostTestProbe { CpuTimes = new FurionSandboxHostCpuTimes(1000, 800) };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);
        _ = sampler.SampleOnce();

        time.Advance(TimeSpan.FromSeconds(2));
        probe.CpuTimes = new FurionSandboxHostCpuTimes(1200, 900);
        var second = sampler.SampleOnce();

        await Assert.That(second.CpuUsagePercent).IsEqualTo(50d);
        await Assert.That(second.ProcessCpuUsagePercent).IsNull();
        await Assert.That(second.TotalMemoryBytes).IsNull();
        await Assert.That(second.MemoryUsagePercent).IsNull();
    }

    /// <summary>
    /// 验证宿主进程 CPU 使用率按累计处理器时间与逻辑处理器数计算
    /// </summary>
    [Test]
    public async Task CalculateProcessCpuUsage_HandlesDeltaAndBounds()
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

        await Assert.That(FurionSandboxHostMetricsSampler.CalculateProcessCpuUsage(
            TimeSpan.FromSeconds(10),
            start,
            TimeSpan.FromSeconds(10.4),
            start.AddSeconds(2),
            4)).IsEqualTo(5d);
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateProcessCpuUsage(
            TimeSpan.FromSeconds(10),
            start,
            TimeSpan.FromSeconds(10),
            start.AddSeconds(2),
            4)).IsEqualTo(0d);
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateProcessCpuUsage(
            TimeSpan.FromSeconds(10),
            start,
            TimeSpan.FromSeconds(20),
            start.AddSeconds(2),
            4)).IsEqualTo(100d);
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateProcessCpuUsage(
            TimeSpan.FromSeconds(10),
            start,
            TimeSpan.FromSeconds(11),
            start,
            4)).IsNull();
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateProcessCpuUsage(
            TimeSpan.FromSeconds(10),
            start,
            TimeSpan.FromSeconds(9),
            start.AddSeconds(2),
            4)).IsNull();
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateProcessCpuUsage(
            TimeSpan.FromSeconds(10),
            start,
            TimeSpan.FromSeconds(11),
            start.AddSeconds(2),
            0)).IsNull();
    }

    /// <summary>
    /// 验证连续采样计算宿主进程 CPU 使用率并记录工作集
    /// </summary>
    [Test]
    public async Task SampleOnce_ProcessUsageComputesCpuAndWorkingSet()
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var time = new FakeTimeProvider(start);
        var probe = new FurionSandboxHostTestProbe
        {
            ProcessUsage = new FurionSandboxHostProcessUsage(256 * 1024 * 1024, TimeSpan.FromSeconds(10))
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);

        var first = sampler.SampleOnce();

        await Assert.That(first.ProcessCpuUsagePercent).IsNull();
        await Assert.That(first.ProcessWorkingSetBytes).IsEqualTo(256L * 1024 * 1024);

        probe.ProcessUsage = new FurionSandboxHostProcessUsage(300 * 1024 * 1024, TimeSpan.FromSeconds(10.4));
        time.Advance(TimeSpan.FromSeconds(2));
        var second = sampler.SampleOnce();

        await Assert.That(second.ProcessWorkingSetBytes).IsEqualTo(300L * 1024 * 1024);
        await Assert.That(second.ProcessCpuUsagePercent).IsNotNull();
        await Assert.That(second.ProcessCpuUsagePercent!.Value).IsGreaterThanOrEqualTo(0d);
        await Assert.That(second.ProcessCpuUsagePercent.Value).IsLessThanOrEqualTo(100d);
    }

    /// <summary>
    /// 验证 CPU 使用率计算处理零差值、负差值、越界空闲值与舍入
    /// </summary>
    [Test]
    public async Task CalculateCpuUsage_HandlesBoundariesAndRounding()
    {
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateCpuUsage(
            new FurionSandboxHostCpuTimes(100, 40),
            new FurionSandboxHostCpuTimes(200, 90))).IsEqualTo(50d);
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateCpuUsage(
            new FurionSandboxHostCpuTimes(100, 40),
            new FurionSandboxHostCpuTimes(200, 200))).IsEqualTo(0d);
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateCpuUsage(
            new FurionSandboxHostCpuTimes(100, 40),
            new FurionSandboxHostCpuTimes(150, 0))).IsEqualTo(100d);
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateCpuUsage(
            new FurionSandboxHostCpuTimes(200, 100),
            new FurionSandboxHostCpuTimes(200, 100))).IsNull();
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateCpuUsage(
            new FurionSandboxHostCpuTimes(200, 100),
            new FurionSandboxHostCpuTimes(100, 50))).IsNull();
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateCpuUsage(
            new FurionSandboxHostCpuTimes(0, 0),
            new FurionSandboxHostCpuTimes(3, 1))).IsEqualTo(66.67d);
    }

    /// <summary>
    /// 验证趋势只保留最近 60 个采样点
    /// </summary>
    [Test]
    public async Task Trend_IsBoundedToCapacity()
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var time = new FakeTimeProvider(start);
        var probe = new FurionSandboxHostTestProbe
        {
            CpuTimes = new FurionSandboxHostCpuTimes(100, 50),
            Memory = new FurionSandboxHostMemoryReading(1000, 600)
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);

        for (var index = 0; index < FurionSandboxHostMetricsSampler.Capacity + 5; index++)
        {
            if (index > 0)
            {
                time.Advance(TimeSpan.FromSeconds(1));
                probe.CpuTimes = new FurionSandboxHostCpuTimes(100 + index * 10, 50 + index * 5);
            }

            _ = sampler.SampleOnce();
        }

        var state = sampler.Read();

        await Assert.That(state.Trend.Count).IsEqualTo(FurionSandboxHostMetricsSampler.Capacity);
        await Assert.That(state.Trend[0].SampledAtUtc).IsEqualTo(start.AddSeconds(5));
        await Assert.That(state.Trend[^1].SampledAtUtc).IsEqualTo(start.AddSeconds(64));
        await Assert.That(state.Latest.SampledAtUtc).IsEqualTo(start.AddSeconds(64));
        await Assert.That(state.Latest.MemoryUsagePercent).IsEqualTo(40d);
        await Assert.That(state.Trend.Count).IsEqualTo(FurionSandboxHostMetricsSampler.Capacity);
    }

    /// <summary>
    /// 验证读取前还没有采样点时会立即补一次采样
    /// </summary>
    [Test]
    public async Task Read_BeforeAnySample_ProducesOneSample()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var probe = new FurionSandboxHostTestProbe { Memory = new FurionSandboxHostMemoryReading(2000, 500) };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);

        var state = sampler.Read();

        await Assert.That(state.Trend.Count).IsEqualTo(1);
        await Assert.That(state.Latest.CpuUsagePercent).IsNull();
        await Assert.That(state.Latest.MemoryUsagePercent).IsEqualTo(75d);
    }

    /// <summary>
    /// 验证探针抛出可降级异常时继续采样并保留空指标
    /// </summary>
    [Test]
    public async Task SampleOnce_ProbeFailureKeepsSamplingWithNullMetrics()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var probe = new FurionSandboxHostTestProbe
        {
            Failure = new IOException("probe unavailable"),
            Memory = new FurionSandboxHostMemoryReading(1000, 500)
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);

        var failed = sampler.SampleOnce();

        await Assert.That(failed.CpuUsagePercent).IsNull();
        await Assert.That(failed.TotalMemoryBytes).IsNull();
        await Assert.That(failed.MemoryUsagePercent).IsNull();
        await Assert.That(failed.ProcessCount).IsNull();
        await Assert.That(failed.ProcessCpuUsagePercent).IsNull();
        await Assert.That(failed.ProcessWorkingSetBytes).IsNull();
        await Assert.That(failed.Disks.Count).IsEqualTo(0);

        probe.Failure = null;
        probe.CpuTimes = new FurionSandboxHostCpuTimes(100, 80);
        time.Advance(TimeSpan.FromSeconds(2));
        var recoveredFirst = sampler.SampleOnce();
        probe.CpuTimes = new FurionSandboxHostCpuTimes(200, 130);
        time.Advance(TimeSpan.FromSeconds(2));
        var recoveredSecond = sampler.SampleOnce();

        await Assert.That(recoveredFirst.TotalMemoryBytes).IsEqualTo(1000);
        await Assert.That(recoveredFirst.CpuUsagePercent).IsNull();
        await Assert.That(recoveredSecond.CpuUsagePercent).IsEqualTo(50d);
        await Assert.That(sampler.Read().Trend.Count).IsEqualTo(3);
    }

    /// <summary>
    /// 验证后台服务按两秒间隔采样并可在取消后停止
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BackgroundService_SamplesOnIntervalWithFakeTime(CancellationToken cancellationToken)
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var time = new FakeTimeProvider(start);
        var probe = new FurionSandboxHostTestProbe
        {
            CpuTimes = new FurionSandboxHostCpuTimes(100, 50),
            Memory = new FurionSandboxHostMemoryReading(1000, 500)
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, time);
        await sampler.StartAsync(cancellationToken);
        try
        {
            await TestWait.WaitUntilAsync(
                () => probe.CpuReadLog.Count >= 1,
                TimeSpan.FromSeconds(5),
                cancellationToken);
            probe.CpuTimes = new FurionSandboxHostCpuTimes(200, 100);
            await TestWait.WaitUntilAsync(
                () =>
                {
                    if (sampler.Read().Trend.Count >= 2)
                    {
                        return true;
                    }

                    time.Advance(TimeSpan.FromMilliseconds(250));
                    return false;
                },
                TimeSpan.FromSeconds(5),
                cancellationToken);
        }
        finally
        {
            await sampler.StopAsync(CancellationToken.None);
        }

        var state = sampler.Read();
        await Assert.That(state.Trend.Count).IsEqualTo(2);
        await Assert.That(state.Trend[1].CpuUsagePercent).IsEqualTo(50d);
        await Assert.That(state.Latest.SampledAtUtc).IsGreaterThan(start);
    }
}
