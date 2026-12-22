// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Sandbox.HostMonitoring;
using Microsoft.Extensions.Configuration;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主资源探针本机测试
/// </summary>
/// <remarks>
/// 在 Windows、Linux 与 macOS 上验证真实探针能读出可用数据。
/// 只断言下界与结构，不断言机器相关数值。
/// </remarks>
public sealed class FurionSandboxHostResourceProbeTests
{
    /// <summary>
    /// 验证真实探针能读出 CPU 时间、内存与物理内核
    /// </summary>
    [Test]
    public async Task ResourceProbe_ReadsPlatformMetrics()
    {
        var probe = new FurionSandboxHostResourceProbe();

        var cpu = probe.ReadCpuTimes();
        var memory = probe.ReadMemory();
        var cores = probe.ReadPhysicalCoreCount();
        var processCount = probe.ReadProcessCount();
        var disks = probe.ReadDisks();
        var systemDiskIo = probe.ReadSystemDiskIo();
        var systemUptime = probe.ReadSystemUptimeSeconds();
        var kernelVersion = probe.ReadKernelVersion();

        await Assert.That(cpu).IsNotNull();
        await Assert.That(cpu!.Value.TotalTicks).IsGreaterThan(0);
        await Assert.That(cpu.Value.IdleTicks).IsGreaterThanOrEqualTo(0);
        await Assert.That(cpu.Value.IdleTicks).IsLessThanOrEqualTo(cpu.Value.TotalTicks);
        await Assert.That(memory).IsNotNull();
        await Assert.That(memory!.Value.TotalBytes).IsGreaterThan(0);
        await Assert.That(memory.Value.AvailableBytes).IsGreaterThanOrEqualTo(0);
        await Assert.That(memory.Value.AvailableBytes).IsLessThanOrEqualTo(memory.Value.TotalBytes);
        if (cores is not null)
        {
            await Assert.That(cores.Value).IsGreaterThan(0);
        }

        await Assert.That(processCount).IsNotNull();
        await Assert.That(processCount!.Value).IsGreaterThan(0);
        await Assert.That(disks.Count).IsGreaterThan(0);
        await Assert.That(disks.All(static disk => disk.TotalBytes > 0 && disk.AvailableBytes >= 0 && disk.AvailableBytes <= disk.TotalBytes)).IsTrue();
        if (!OperatingSystem.IsMacOS())
        {
            await Assert.That(systemDiskIo).IsNotNull();
            await Assert.That(systemDiskIo!.Value.ReadBytes).IsGreaterThanOrEqualTo(0);
            await Assert.That(systemDiskIo.Value.WriteBytes).IsGreaterThanOrEqualTo(0);
        }

        await Assert.That(systemUptime).IsNotNull();
        await Assert.That(systemUptime!.Value).IsGreaterThan(0d);
        await Assert.That(kernelVersion).IsNotNull();
        await Assert.That(kernelVersion!.Trim()).IsNotEmpty();
    }

    /// <summary>
    /// 验证真实监控读取面能生成包含系统信息的快照
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Monitor_CreateSnapshot_ReturnsPopulatedSystemAndHardware(CancellationToken cancellationToken)
    {
        var probe = new FurionSandboxHostResourceProbe();
        var sampler = new FurionSandboxHostMetricsSampler(probe, new FurionSandboxHostTestRuntimeObservation
        {
            Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, DateTimeOffset.UtcNow, 1, 12.5, 256L * 1024 * 1024, null, null)
        });
        _ = sampler.SampleOnce();
        await Task.Delay(20, cancellationToken);
        _ = sampler.SampleOnce();
        var configuration = new ConfigurationBuilder().Build();
        var inspector = new FurionSandboxHostSystemInspector(
            new FurionSandboxHostTestEnvironment { EnvironmentName = "Testing" },
            configuration,
            probe,
            sampler);
        var monitor = new FurionSandboxHostMonitor(inspector);

        var snapshot = monitor.CreateSnapshot();

        await Assert.That(snapshot.SystemInfo.OperatingSystem).IsNotEmpty();
        await Assert.That(snapshot.SystemInfo.HostName).IsNotEmpty();
        await Assert.That(snapshot.SystemInfo.TimeZone.Id).IsNotEmpty();
        await Assert.That(snapshot.SystemInfo.UptimeSeconds).IsNotNull();
        await Assert.That(snapshot.SystemInfo.UptimeSeconds!.Value).IsGreaterThan(0d);
        await Assert.That(snapshot.SystemInfo.KernelVersion).IsNotNull();
        await Assert.That(snapshot.SystemInfo.KernelVersion!.Trim()).IsNotEmpty();
        await Assert.That(snapshot.ApplicationInfo.ProcessId).IsEqualTo(Environment.ProcessId);
        await Assert.That(snapshot.Hardware.LogicalProcessors).IsGreaterThan(0);
        await Assert.That(snapshot.Hardware.TotalMemoryBytes).IsNotNull();
        await Assert.That(snapshot.Hardware.ProcessCount!.Value).IsGreaterThan(0);
        await Assert.That(snapshot.ApplicationInfo.ProcessWorkingSetBytes).IsNotNull();
        await Assert.That(snapshot.ApplicationInfo.ProcessCpuUsagePercent).IsNotNull();
        await Assert.That(snapshot.Trend.Samples.Count).IsGreaterThanOrEqualTo(2);
    }
}
