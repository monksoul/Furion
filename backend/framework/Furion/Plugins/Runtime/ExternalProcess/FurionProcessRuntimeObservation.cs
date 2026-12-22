// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel;

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程运行信息查询面的实现
/// </summary>
/// <remarks>
/// 按进程标识保留上一次读数，用于计算 CPU 使用率与磁盘 IO 速率。
/// 最多保留 64 个进程，超出后移除最早读数的进程。
/// </remarks>
internal sealed class FurionProcessRuntimeObservation : IFurionProcessRuntimeObservation
{
    /// <summary>
    /// 保留读数的进程数上限
    /// </summary>
    private const int Capacity = 64;

    /// <summary>
    /// 进程磁盘 IO 读数面
    /// </summary>
    private readonly IFurionProcessIoObservation _ioProbe;

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 读数同步锁
    /// </summary>
    private readonly object _gate = new();

    /// <summary>
    /// 上一次读数
    /// </summary>
    private readonly Dictionary<int, ProcessReading> _previous = new();

    /// <summary>
    /// 初始化进程运行信息查询面
    /// </summary>
    /// <param name="ioProbe">进程磁盘 IO 读数面</param>
    /// <param name="timeProvider">时间提供器，默认空时用系统时钟</param>
    /// <exception cref="ArgumentNullException">磁盘 IO 读数面为空时抛出</exception>
    public FurionProcessRuntimeObservation(IFurionProcessIoObservation ioProbe, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(ioProbe);
        _ioProbe = ioProbe;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public FurionProcessRuntimeSnapshot? Get(int processId)
    {
        if (processId <= 0)
        {
            return null;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.HasExited)
            {
                return null;
            }

            var now = _timeProvider.GetUtcNow();
            var startedAtUtc = new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
            var cpuTime = process.TotalProcessorTime;
            var workingSetBytes = Math.Max(0, process.WorkingSet64);
            var ioRead = _ioProbe.TryRead(processId, out var io);

            lock (_gate)
            {
                _previous.TryGetValue(processId, out var previous);
                if (previous is not null && previous.StartedAtUtc != startedAtUtc)
                {
                    previous = null;
                }

                double? cpuUsagePercent = null;
                double? diskReadBytesPerSecond = null;
                double? diskWriteBytesPerSecond = null;
                if (previous is not null)
                {
                    cpuUsagePercent = CalculateCpuUsage(previous.CpuTime, previous.SampledAtUtc, cpuTime, now, Environment.ProcessorCount);
                    if (ioRead && previous.IoRead)
                    {
                        diskReadBytesPerSecond = CalculateIoRate(previous.Io.ReadBytes, io.ReadBytes, previous.SampledAtUtc, now);
                        diskWriteBytesPerSecond = CalculateIoRate(previous.Io.WriteBytes, io.WriteBytes, previous.SampledAtUtc, now);
                    }
                }

                _previous[processId] = new ProcessReading(startedAtUtc, now, cpuTime, ioRead, io);
                while (_previous.Count > Capacity)
                {
                    var oldestKey = 0;
                    DateTimeOffset? oldestAt = null;
                    foreach (var item in _previous)
                    {
                        if (oldestAt is null || item.Value.SampledAtUtc < oldestAt)
                        {
                            oldestKey = item.Key;
                            oldestAt = item.Value.SampledAtUtc;
                        }
                    }

                    _ = _previous.Remove(oldestKey);
                }

                var uptimeSeconds = Math.Round(Math.Max(0d, (now - startedAtUtc).TotalSeconds), 2, MidpointRounding.AwayFromZero);
                return new FurionProcessRuntimeSnapshot(processId, startedAtUtc, uptimeSeconds, cpuUsagePercent, workingSetBytes, diskReadBytesPerSecond, diskWriteBytesPerSecond);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or ObjectDisposedException or NotSupportedException or Win32Exception or COMException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public FurionProcessRuntimeSnapshot? GetCurrentProcess() => Get(Environment.ProcessId);

    /// <summary>
    /// 按两次读数计算 CPU 使用率
    /// </summary>
    /// <param name="previousCpuTime">上一次累计处理器时间</param>
    /// <param name="previousSampledAtUtc">上一次读数时刻</param>
    /// <param name="currentCpuTime">本次累计处理器时间</param>
    /// <param name="currentSampledAtUtc">本次读数时刻</param>
    /// <param name="logicalProcessors">逻辑处理器数</param>
    /// <returns>使用率百分比，无法计算时为空</returns>
    private static double? CalculateCpuUsage(TimeSpan previousCpuTime, DateTimeOffset previousSampledAtUtc, TimeSpan currentCpuTime, DateTimeOffset currentSampledAtUtc, int logicalProcessors)
    {
        var wallSeconds = (currentSampledAtUtc - previousSampledAtUtc).TotalSeconds;
        var cpuSeconds = (currentCpuTime - previousCpuTime).TotalSeconds;
        if (wallSeconds <= 0 || cpuSeconds < 0 || logicalProcessors <= 0)
        {
            return null;
        }

        var usage = cpuSeconds * 100d / (wallSeconds * logicalProcessors);
        return Math.Round(Math.Clamp(usage, 0d, 100d), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 按两次累计读数计算每秒字节数
    /// </summary>
    /// <param name="previousBytes">上一次累计字节数</param>
    /// <param name="currentBytes">本次累计字节数</param>
    /// <param name="previousSampledAtUtc">上一次读数时刻</param>
    /// <param name="currentSampledAtUtc">本次读数时刻</param>
    /// <returns>每秒字节数，无法计算时为空</returns>
    private static double? CalculateIoRate(long previousBytes, long currentBytes, DateTimeOffset previousSampledAtUtc, DateTimeOffset currentSampledAtUtc)
    {
        var wallSeconds = (currentSampledAtUtc - previousSampledAtUtc).TotalSeconds;
        var delta = currentBytes - previousBytes;
        if (wallSeconds <= 0 || delta < 0)
        {
            return null;
        }

        return Math.Round(delta / wallSeconds, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 一次进程读数
    /// </summary>
    /// <param name="StartedAtUtc">进程启动时间</param>
    /// <param name="SampledAtUtc">读数时刻</param>
    /// <param name="CpuTime">累计处理器时间</param>
    /// <param name="IoRead">磁盘 IO 是否读取成功</param>
    /// <param name="Io">累计磁盘 IO</param>
    private sealed record ProcessReading(DateTimeOffset StartedAtUtc, DateTimeOffset SampledAtUtc, TimeSpan CpuTime, bool IoRead, FurionProcessIoReading Io);
}
