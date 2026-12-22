// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Sandbox.HostMonitoring;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 系统磁盘 IO 采样测试
/// </summary>
public sealed class FurionSandboxSystemDiskIoTests
{
    /// <summary>
    /// 验证首次采样没有系统磁盘 IO 速率
    /// </summary>
    [Test]
    public async Task SampleOnce_FirstRead_HasNoSystemDiskIoRate()
    {
        var observation = new FurionSandboxHostTestRuntimeObservation
        {
            Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, DateTimeOffset.UtcNow, 1, null, 100, 1, 1)
        };
        var probe = new FurionSandboxHostTestProbe { SystemDiskIo = new FurionSandboxHostSystemDiskIoReading(0, 0) };
        var sampler = new FurionSandboxHostMetricsSampler(probe, observation);

        var sample = sampler.SampleOnce();

        await Assert.That(sample.SystemDiskIoRate).IsNull();
        await Assert.That(sample.ProcessDiskIoRate).IsNotNull();
    }

    /// <summary>
    /// 验证系统磁盘 IO 速率与进程磁盘 IO 速率独立
    /// </summary>
    [Test]
    public async Task SampleOnce_SystemAndProcessDiskIoAreIndependent()
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var time = new FakeTimeProvider(start);
        var probe = new FurionSandboxHostTestProbe { SystemDiskIo = new FurionSandboxHostSystemDiskIoReading(0, 0) };
        var observation = new FurionSandboxHostTestRuntimeObservation
        {
            Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, start, 1, null, 100, 1, 1)
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, observation, time);
        _ = sampler.SampleOnce();

        probe.SystemDiskIo = new FurionSandboxHostSystemDiskIoReading(20 * 1024 * 1024, 5 * 1024 * 1024);
        time.Advance(TimeSpan.FromSeconds(2));
        var sample = sampler.SampleOnce();

        await Assert.That(sample.SystemDiskIoRate).IsNotNull();
        await Assert.That(sample.SystemDiskIoRate!.Value.ReadBytesPerSecond).IsEqualTo(10d * 1024 * 1024);
        await Assert.That(sample.SystemDiskIoRate.Value.WriteBytesPerSecond).IsEqualTo(2.5d * 1024 * 1024);
        await Assert.That(sample.ProcessDiskIoRate!.Value.ReadBytesPerSecond).IsEqualTo(1d);
    }

    /// <summary>
    /// 验证系统磁盘 IO 读数失败时速率为空
    /// </summary>
    [Test]
    public async Task SampleOnce_SystemDiskIoUnavailable_HasNoRate()
    {
        var probe = new FurionSandboxHostTestProbe();
        var observation = new FurionSandboxHostTestRuntimeObservation
        {
            Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, DateTimeOffset.UtcNow, 1, null, 100, 1, 1)
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, observation);
        _ = sampler.SampleOnce();

        var sample = sampler.SampleOnce();

        await Assert.That(sample.SystemDiskIoRate).IsNull();
        await Assert.That(sample.ProcessDiskIoRate).IsNotNull();
    }

    /// <summary>
    /// 验证速率计算处理零差值与负差值
    /// </summary>
    [Test]
    public async Task CalculateDiskIoRate_HandlesBounds()
    {
        var at = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var previous = new FurionSandboxHostSystemDiskIoReading(100, 200);

        await Assert.That(FurionSandboxHostMetricsSampler.CalculateDiskIoRate(previous, new FurionSandboxHostSystemDiskIoReading(300, 600), at, at.AddSeconds(2))).IsNotNull();
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateDiskIoRate(previous, new FurionSandboxHostSystemDiskIoReading(100, 200), at, at.AddSeconds(2))).IsNotNull();
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateDiskIoRate(previous, new FurionSandboxHostSystemDiskIoReading(99, 200), at, at.AddSeconds(2))).IsNull();
        await Assert.That(FurionSandboxHostMetricsSampler.CalculateDiskIoRate(previous, new FurionSandboxHostSystemDiskIoReading(300, 600), at, at)).IsNull();
    }

    /// <summary>
    /// 验证 Linux 磁盘统计解析跳过分区与虚拟设备
    /// </summary>
    [Test]
    public async Task ParseLinuxDiskStats_SkipsPartitionsAndVirtualDevices()
    {
        var content = string.Join('\n',
            "   8       0 sda 100 0 1000 0 200 0 2000 0 0 0 0",
            "   8       1 sda1 50 0 500 0 100 0 1000 0 0 0 0",
            "   7       0 loop0 10 0 100 0 10 0 100 0 0 0 0",
            " 259       0 nvme0n1 40 0 400 0 80 0 800 0 0 0 0",
            " 259       1 nvme0n1p1 20 0 200 0 40 0 400 0 0 0 0",
            "   8      16 sdaa 10 0 100 0 20 0 200 0 0 0 0");

        var reading = FurionSandboxHostSystemParsers.ParseLinuxDiskStats(content);

        await Assert.That(reading).IsNotNull();
        await Assert.That(reading!.Value.ReadBytes).IsEqualTo((1000 + 400 + 100) * 512);
        await Assert.That(reading.Value.WriteBytes).IsEqualTo((2000 + 800 + 200) * 512);
    }
}
