// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Sandbox.HostMonitoring;
using Furion.Sandbox.Models;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using System.Collections.Concurrent;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主资源探针测试替身
/// </summary>
internal sealed class FurionSandboxHostTestProbe : IFurionSandboxHostResourceProbe
{
    /// <summary>
    /// CPU 累计时间片
    /// </summary>
    public FurionSandboxHostCpuTimes? CpuTimes { get; set; }

    /// <summary>
    /// 物理内存读数
    /// </summary>
    public FurionSandboxHostMemoryReading? Memory { get; set; }

    /// <summary>
    /// 物理内核数
    /// </summary>
    public int? PhysicalCores { get; set; }

    /// <summary>
    /// 宿主进程数
    /// </summary>
    public int? ProcessCount { get; set; }

    /// <summary>
    /// 系统磁盘 IO 累计读数
    /// </summary>
    public FurionSandboxHostSystemDiskIoReading? SystemDiskIo { get; set; }

    /// <summary>
    /// 磁盘卷读数
    /// </summary>
    public IReadOnlyList<FurionSandboxHostDiskReading> Disks { get; set; } = [];

    /// <summary>
    /// 系统运行秒数
    /// </summary>
    public double? SystemUptimeSeconds { get; set; }

    /// <summary>
    /// 内核版本
    /// </summary>
    public string? KernelVersion { get; set; }

    /// <summary>
    /// 非空时所有读取抛出该异常
    /// </summary>
    public Exception? Failure { get; set; }

    /// <summary>
    /// 物理内核读取次数
    /// </summary>
    public int PhysicalCoreReads { get; private set; }

    /// <summary>
    /// 磁盘读取次数
    /// </summary>
    public int DiskReads { get; private set; }

    /// <summary>
    /// CPU 读取记录
    /// </summary>
    public ConcurrentQueue<FurionSandboxHostCpuTimes?> CpuReadLog { get; } = new();

    /// <inheritdoc />
    public FurionSandboxHostCpuTimes? ReadCpuTimes()
    {
        ThrowIfFailed();
        CpuReadLog.Enqueue(CpuTimes);
        return CpuTimes;
    }

    /// <inheritdoc />
    public FurionSandboxHostMemoryReading? ReadMemory()
    {
        ThrowIfFailed();
        return Memory;
    }

    /// <inheritdoc />
    public int? ReadPhysicalCoreCount()
    {
        ThrowIfFailed();
        PhysicalCoreReads++;
        return PhysicalCores;
    }

    /// <inheritdoc />
    public int? ReadProcessCount()
    {
        ThrowIfFailed();
        return ProcessCount;
    }

    /// <inheritdoc />
    public FurionSandboxHostSystemDiskIoReading? ReadSystemDiskIo()
    {
        ThrowIfFailed();
        return SystemDiskIo;
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionSandboxHostDiskReading> ReadDisks()
    {
        ThrowIfFailed();
        DiskReads++;
        return Disks;
    }

    /// <inheritdoc />
    public double? ReadSystemUptimeSeconds()
    {
        ThrowIfFailed();
        return SystemUptimeSeconds;
    }

    /// <inheritdoc />
    public string? ReadKernelVersion()
    {
        ThrowIfFailed();
        return KernelVersion;
    }

    /// <summary>
    /// 在配置了失败时抛出异常
    /// </summary>
    private void ThrowIfFailed()
    {
        if (Failure is not null)
        {
            throw Failure;
        }
    }
}

/// <summary>
/// 宿主环境测试替身
/// </summary>
internal sealed class FurionSandboxHostTestEnvironment : IHostEnvironment
{
    /// <inheritdoc />
    public string EnvironmentName { get; set; } = "Development";

    /// <inheritdoc />
    public string ApplicationName { get; set; } = "Furion.Sandbox.Tests";

    /// <inheritdoc />
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

    /// <inheritdoc />
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

/// <summary>
/// 进程运行信息查询面测试替身
/// </summary>
internal sealed class FurionSandboxHostTestRuntimeObservation : IFurionProcessRuntimeObservation
{
    /// <summary>
    /// 返回的进程运行信息
    /// </summary>
    public FurionProcessRuntimeSnapshot? Snapshot { get; set; }

    /// <inheritdoc />
    public FurionProcessRuntimeSnapshot? Get(int processId) => Snapshot;

    /// <inheritdoc />
    public FurionProcessRuntimeSnapshot? GetCurrentProcess() => Snapshot;
}

/// <summary>
/// 宿主监控读取面测试替身
/// </summary>
internal sealed class FurionSandboxHostTestMonitor : IFurionSandboxHostMonitor
{
    /// <summary>
    /// 返回的监控快照
    /// </summary>
    public FurionSandboxHostMonitorRow? Snapshot { get; set; }

    /// <inheritdoc />
    public FurionSandboxHostMonitorRow CreateSnapshot() =>
        Snapshot ?? throw new InvalidOperationException("The test snapshot has not been configured.");
}
