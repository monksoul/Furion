// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Microsoft.Extensions.Hosting;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主资源采样点
/// </summary>
/// <param name="SampledAtUtc">采样时刻</param>
/// <param name="CpuUsagePercent">CPU 使用率百分比</param>
/// <param name="TotalMemoryBytes">物理内存总量字节数</param>
/// <param name="UsedMemoryBytes">已用物理内存字节数</param>
/// <param name="AvailableMemoryBytes">可用物理内存字节数</param>
/// <param name="MemoryUsagePercent">内存使用率百分比</param>
/// <param name="ProcessCpuUsagePercent">宿主进程 CPU 使用率百分比</param>
/// <param name="ProcessWorkingSetBytes">宿主进程工作集字节数</param>
/// <param name="ProcessCount">宿主进程数</param>
/// <param name="ProcessDiskIoRate">宿主进程磁盘 IO 速率，尚未完成两次采样时为空</param>
/// <param name="SystemDiskIoRate">系统磁盘 IO 速率，尚未完成两次采样时为空</param>
/// <param name="Disks">磁盘卷读数</param>
internal sealed record FurionSandboxHostSample(
    DateTimeOffset SampledAtUtc,
    double? CpuUsagePercent,
    long? TotalMemoryBytes,
    long? UsedMemoryBytes,
    long? AvailableMemoryBytes,
    double? MemoryUsagePercent,
    double? ProcessCpuUsagePercent,
    long? ProcessWorkingSetBytes,
    int? ProcessCount,
    FurionSandboxHostDiskIoRate? ProcessDiskIoRate,
    FurionSandboxHostDiskIoRate? SystemDiskIoRate,
    IReadOnlyList<FurionSandboxHostDiskReading> Disks);

/// <summary>
/// 宿主采样状态
/// </summary>
/// <param name="Latest">最新采样点</param>
/// <param name="Trend">按时间从旧到新的采样点列表</param>
internal sealed record FurionSandboxHostSamplerState(FurionSandboxHostSample Latest, IReadOnlyList<FurionSandboxHostSample> Trend);

/// <summary>
/// 宿主资源定时采样器
/// </summary>
/// <remarks>
/// 每 2 秒采样一次，最多保留 60 个采样点，共覆盖约 2 分钟。
/// 磁盘读数每 10 秒读取一次，期间复用缓存。
/// 采样点只保存在内存中，随插件卸载释放。
/// 所有公开读取在同一个锁内复制，采样与读取可并发调用。
/// </remarks>
internal sealed class FurionSandboxHostMetricsSampler : BackgroundService
{
    /// <summary>
    /// 最多保留的采样点数
    /// </summary>
    public const int Capacity = 60;

    /// <summary>
    /// 采样间隔
    /// </summary>
    public static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 宿主资源探针
    /// </summary>
    private readonly IFurionSandboxHostResourceProbe _probe;

    /// <summary>
    /// 时间提供者
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 采样状态同步锁
    /// </summary>
    private readonly object _gate = new();

    /// <summary>
    /// 有界采样队列
    /// </summary>
    private readonly Queue<FurionSandboxHostSample> _trend = new();

    /// <summary>
    /// 上一次 CPU 累计时间片
    /// </summary>
    private FurionSandboxHostCpuTimes? _previousCpu;

    /// <summary>
    /// 进程运行信息查询面
    /// </summary>
    private readonly IFurionProcessRuntimeObservation _processRuntimeObservation;

    /// <summary>
    /// 上一次系统磁盘 IO 累计读数
    /// </summary>
    private FurionSandboxHostSystemDiskIoReading? _previousSystemDiskIo;

    /// <summary>
    /// 上一次系统磁盘 IO 采样时刻
    /// </summary>
    private DateTimeOffset? _previousSystemIoSampledAtUtc;

    /// <summary>
    /// 磁盘采样间隔
    /// </summary>
    private static readonly TimeSpan s_diskSampleInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 磁盘读数缓存
    /// </summary>
    private IReadOnlyList<FurionSandboxHostDiskReading> _cachedDisks = [];

    /// <summary>
    /// 上一次磁盘采样时刻
    /// </summary>
    private DateTimeOffset? _disksSampledAtUtc;

    /// <summary>
    /// 最新采样点
    /// </summary>
    private FurionSandboxHostSample? _latest;

    /// <summary>
    /// 初始化宿主资源采样器
    /// </summary>
    /// <param name="probe">宿主资源探针</param>
    /// <param name="processRuntimeObservation">进程运行信息查询面</param>
    /// <param name="timeProvider">时间提供者，默认空时取系统时间</param>
    /// <exception cref="ArgumentNullException">资源探针或进程运行信息查询面为空时抛出</exception>
    public FurionSandboxHostMetricsSampler(IFurionSandboxHostResourceProbe probe, IFurionProcessRuntimeObservation processRuntimeObservation, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(processRuntimeObservation);
        _probe = probe;
        _processRuntimeObservation = processRuntimeObservation;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 读取最新采样与完整趋势
    /// </summary>
    /// <returns>同一时刻的采样状态</returns>
    internal FurionSandboxHostSamplerState Read()
    {
        lock (_gate)
        {
            var latest = _latest ?? SampleLocked();
            return new FurionSandboxHostSamplerState(latest, _trend.ToArray());
        }
    }

    /// <summary>
    /// 立即采样一次
    /// </summary>
    /// <returns>本次采样点</returns>
    internal FurionSandboxHostSample SampleOnce()
    {
        lock (_gate)
        {
            return SampleLocked();
        }
    }

    /// <summary>
    /// 按 CPU 累计时间片计算使用率
    /// </summary>
    /// <param name="previous">上一次累计时间片</param>
    /// <param name="current">本次累计时间片</param>
    /// <returns>使用率百分比，时间片没有增长时为空</returns>
    internal static double? CalculateCpuUsage(FurionSandboxHostCpuTimes previous, FurionSandboxHostCpuTimes current)
    {
        var totalDelta = current.TotalTicks - previous.TotalTicks;
        if (totalDelta <= 0)
        {
            return null;
        }

        var idleDelta = Math.Clamp(current.IdleTicks - previous.IdleTicks, 0, totalDelta);
        var usage = (totalDelta - idleDelta) * 100d / totalDelta;
        return Math.Round(Math.Clamp(usage, 0d, 100d), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 按两次累计读数计算磁盘 IO 速率
    /// </summary>
    /// <param name="previous">上一次累计读数</param>
    /// <param name="current">本次累计读数</param>
    /// <param name="previousSampledAtUtc">上一次采样时刻</param>
    /// <param name="currentSampledAtUtc">本次采样时刻</param>
    /// <returns>读写速率，无法计算时为空</returns>
    internal static FurionSandboxHostDiskIoRate? CalculateDiskIoRate(FurionSandboxHostSystemDiskIoReading previous, FurionSandboxHostSystemDiskIoReading current, DateTimeOffset previousSampledAtUtc, DateTimeOffset currentSampledAtUtc)
    {
        var wallSeconds = (currentSampledAtUtc - previousSampledAtUtc).TotalSeconds;
        var readDelta = current.ReadBytes - previous.ReadBytes;
        var writeDelta = current.WriteBytes - previous.WriteBytes;
        if (wallSeconds <= 0 || readDelta < 0 || writeDelta < 0)
        {
            return null;
        }

        return new FurionSandboxHostDiskIoRate(
            Math.Round(readDelta / wallSeconds, 2, MidpointRounding.AwayFromZero),
            Math.Round(writeDelta / wallSeconds, 2, MidpointRounding.AwayFromZero));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _ = SampleOnce();
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(SampleInterval, _timeProvider, stoppingToken).ConfigureAwait(false);
            _ = SampleOnce();
        }
    }

    /// <summary>
    /// 在锁内完成一次采样并入队
    /// </summary>
    /// <returns>本次采样点</returns>
    private FurionSandboxHostSample SampleLocked()
    {
        var sampledAtUtc = _timeProvider.GetUtcNow();
        var cpuTimes = ReadOrFallback(_probe.ReadCpuTimes, (FurionSandboxHostCpuTimes?)null);
        double? cpuUsagePercent = null;
        if (cpuTimes is { } currentCpu)
        {
            if (_previousCpu is { } previousCpu)
            {
                cpuUsagePercent = CalculateCpuUsage(previousCpu, currentCpu);
            }

            _previousCpu = currentCpu;
        }
        else
        {
            _previousCpu = null;
        }

        var memory = ReadOrFallback(_probe.ReadMemory, (FurionSandboxHostMemoryReading?)null);
        long? totalMemoryBytes = null;
        long? usedMemoryBytes = null;
        long? availableMemoryBytes = null;
        double? memoryUsagePercent = null;
        if (memory is { TotalBytes: > 0 } reading)
        {
            totalMemoryBytes = reading.TotalBytes;
            availableMemoryBytes = Math.Clamp(reading.AvailableBytes, 0, reading.TotalBytes);
            usedMemoryBytes = reading.TotalBytes - availableMemoryBytes;
            memoryUsagePercent = Math.Round(usedMemoryBytes.Value * 100d / reading.TotalBytes, 2, MidpointRounding.AwayFromZero);
        }

        var disks = ReadDisksLocked(sampledAtUtc);
        var processCount = ReadOrFallback(_probe.ReadProcessCount, (int?)null);
        var processRuntime = _processRuntimeObservation.GetCurrentProcess();
        double? processCpuUsagePercent = processRuntime?.CpuUsagePercent;
        long? processWorkingSetBytes = processRuntime?.WorkingSetBytes;
        FurionSandboxHostDiskIoRate? processDiskIoRate = null;
        if (processRuntime is { DiskReadBytesPerSecond: { } readRate, DiskWriteBytesPerSecond: { } writeRate })
        {
            processDiskIoRate = new FurionSandboxHostDiskIoRate(readRate, writeRate);
        }

        FurionSandboxHostDiskIoRate? systemDiskIoRate = null;
        var systemDiskIo = ReadOrFallback(_probe.ReadSystemDiskIo, (FurionSandboxHostSystemDiskIoReading?)null);
        if (systemDiskIo is { } currentSystemIo)
        {
            if (_previousSystemDiskIo is { } previousSystemIo && _previousSystemIoSampledAtUtc is { } previousSystemIoAt)
            {
                systemDiskIoRate = CalculateDiskIoRate(previousSystemIo, currentSystemIo, previousSystemIoAt, sampledAtUtc);
            }

            _previousSystemDiskIo = currentSystemIo;
            _previousSystemIoSampledAtUtc = sampledAtUtc;
        }
        else
        {
            _previousSystemDiskIo = null;
            _previousSystemIoSampledAtUtc = null;
        }

        var sample = new FurionSandboxHostSample(
            sampledAtUtc,
            cpuUsagePercent,
            totalMemoryBytes,
            usedMemoryBytes,
            availableMemoryBytes,
            memoryUsagePercent,
            processCpuUsagePercent,
            processWorkingSetBytes,
            processCount,
            processDiskIoRate,
            systemDiskIoRate,
            disks);
        _latest = sample;
        _trend.Enqueue(sample);
        while (_trend.Count > Capacity)
        {
            _ = _trend.Dequeue();
        }

        return sample;
    }

    /// <summary>
    /// 读取或复用缓存的磁盘读数
    /// </summary>
    /// <param name="sampledAtUtc">当前采样时刻</param>
    /// <returns>磁盘读数列表</returns>
    private IReadOnlyList<FurionSandboxHostDiskReading> ReadDisksLocked(DateTimeOffset sampledAtUtc)
    {
        if (_disksSampledAtUtc is not { } lastSampledAtUtc
            || sampledAtUtc < lastSampledAtUtc
            || sampledAtUtc - lastSampledAtUtc >= s_diskSampleInterval)
        {
            _cachedDisks = ReadOrFallback(_probe.ReadDisks, Array.Empty<FurionSandboxHostDiskReading>());
            _disksSampledAtUtc = sampledAtUtc;
        }

        return _cachedDisks;
    }

    /// <summary>
    /// 读取探针数据并在失败时使用兜底值
    /// </summary>
    /// <typeparam name="T">读取结果类型</typeparam>
    /// <param name="read">读取方法</param>
    /// <param name="fallback">读取失败时的兜底值</param>
    /// <returns>读取结果或兜底值</returns>
    private static T ReadOrFallback<T>(Func<T> read, T fallback)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return fallback;
        }
    }
}
