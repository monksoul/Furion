// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主系统信息组装器
/// </summary>
/// <remarks>
/// 合并运行时固定信息与采样器最新读数。
/// 系统固定信息、物理内核数与进程启动时间只解析一次。
/// 本机地址缓存 30 秒，期间不重复枚举网络接口。
/// </remarks>
internal sealed class FurionSandboxHostSystemInspector
{
    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 宿主配置
    /// </summary>
    private readonly IConfiguration _configuration;

    /// <summary>
    /// 宿主资源探针
    /// </summary>
    private readonly IFurionSandboxHostResourceProbe _probe;

    /// <summary>
    /// 宿主资源采样器
    /// </summary>
    private readonly FurionSandboxHostMetricsSampler _sampler;

    /// <summary>
    /// HTTP 上下文访问器
    /// </summary>
    private readonly IHttpContextAccessor? _httpContextAccessor;

    /// <summary>
    /// 时间提供者
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 物理内核数缓存
    /// </summary>
    private readonly Lazy<int?> _physicalCores;

    /// <summary>
    /// 进程启动时间缓存
    /// </summary>
    private readonly Lazy<DateTimeOffset> _startedAtUtc;

    /// <summary>
    /// 操作系统名称缓存
    /// </summary>
    private readonly Lazy<string> _operatingSystem;

    /// <summary>
    /// 系统时区缓存
    /// </summary>
    private readonly Lazy<TimeZoneInfo> _systemTimeZone;

    /// <summary>
    /// 应用版本缓存
    /// </summary>
    private readonly Lazy<string> _applicationVersion;

    /// <summary>
    /// 应用路径缓存
    /// </summary>
    private readonly Lazy<string> _applicationPath;

    /// <summary>
    /// 内核版本缓存
    /// </summary>
    private readonly Lazy<string?> _kernelVersion;

    /// <summary>
    /// 本机地址缓存时长
    /// </summary>
    private static readonly TimeSpan s_localAddressCacheDuration = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 本机地址缓存锁
    /// </summary>
    private readonly object _localAddressesGate = new();

    /// <summary>
    /// 本机地址缓存
    /// </summary>
    private IReadOnlyList<FurionSandboxHostLocalAddressRow>? _cachedLocalAddresses;

    /// <summary>
    /// 本机地址缓存过期时刻
    /// </summary>
    private DateTimeOffset _localAddressesExpiresAtUtc;

    /// <summary>
    /// 初始化宿主系统信息组装器
    /// </summary>
    /// <param name="environment">宿主环境</param>
    /// <param name="configuration">宿主配置</param>
    /// <param name="probe">宿主资源探针</param>
    /// <param name="sampler">宿主资源采样器</param>
    /// <param name="httpContextAccessor">HTTP 上下文访问器，默认空</param>
    /// <param name="timeProvider">时间提供者，默认空时取系统时间</param>
    /// <exception cref="ArgumentNullException">任一必填依赖为空时抛出</exception>
    public FurionSandboxHostSystemInspector(
        IHostEnvironment environment,
        IConfiguration configuration,
        IFurionSandboxHostResourceProbe probe,
        FurionSandboxHostMetricsSampler sampler,
        IHttpContextAccessor? httpContextAccessor = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(sampler);
        _environment = environment;
        _configuration = configuration;
        _probe = probe;
        _sampler = sampler;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _physicalCores = new Lazy<int?>(probe.ReadPhysicalCoreCount, LazyThreadSafetyMode.ExecutionAndPublication);
        _startedAtUtc = new Lazy<DateTimeOffset>(ResolveProcessStartTimeUtc, LazyThreadSafetyMode.ExecutionAndPublication);
        _operatingSystem = new Lazy<string>(ResolveOperatingSystem, LazyThreadSafetyMode.ExecutionAndPublication);
        _systemTimeZone = new Lazy<TimeZoneInfo>(ResolveSystemTimeZone, LazyThreadSafetyMode.ExecutionAndPublication);
        _applicationVersion = new Lazy<string>(ResolveApplicationVersion, LazyThreadSafetyMode.ExecutionAndPublication);
        _applicationPath = new Lazy<string>(ResolveApplicationPath, LazyThreadSafetyMode.ExecutionAndPublication);
        _kernelVersion = new Lazy<string?>(probe.ReadKernelVersion, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>
    /// 创建宿主监控快照
    /// </summary>
    /// <returns>宿主监控快照</returns>
    internal FurionSandboxHostMonitorRow CreateSnapshot()
    {
        var state = _sampler.Read();
        var now = _timeProvider.GetUtcNow();
        var startedAtUtc = _startedAtUtc.Value;
        var latest = state.Latest;
        var applicationTimeZone = TimeZoneInfo.Local;
        var systemTimeZone = _systemTimeZone.Value;
        var systemInfo = new FurionSandboxHostSystemInfoRow(
            _operatingSystem.Value,
            RuntimeInformation.OSArchitecture.ToString(),
            Environment.MachineName,
            Environment.Is64BitOperatingSystem,
            _environment.EnvironmentName,
            Environment.Version.ToString(),
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.RuntimeIdentifier,
            _probe.ReadSystemUptimeSeconds() is { } systemUptime
                ? Math.Round(Math.Max(0d, systemUptime), 2)
                : null,
            _kernelVersion.Value,
            ToTimeZoneRow(systemTimeZone, now));
        var applicationInfo = new FurionSandboxHostApplicationInfoRow(
            _applicationVersion.Value,
            _applicationPath.Value,
            AppContext.BaseDirectory,
            startedAtUtc,
            Math.Round(Math.Max(0d, (now - startedAtUtc).TotalSeconds), 2),
            Environment.ProcessId,
            latest.ProcessCpuUsagePercent,
            latest.ProcessWorkingSetBytes,
            latest.ProcessDiskIoRate?.ReadBytesPerSecond,
            latest.ProcessDiskIoRate?.WriteBytesPerSecond,
            ReadLocalAddresses(now),
            FurionSandboxHostListeningAddressResolver.Resolve(_configuration, _httpContextAccessor?.HttpContext),
            ToTimeZoneRow(applicationTimeZone, now));
        var hardware = new FurionSandboxHostHardwareInfoRow(
            Environment.ProcessorCount,
            _physicalCores.Value,
            latest.ProcessCount,
            latest.TotalMemoryBytes,
            latest.UsedMemoryBytes,
            latest.AvailableMemoryBytes,
            latest.MemoryUsagePercent,
            latest.CpuUsagePercent,
            latest.SystemDiskIoRate?.ReadBytesPerSecond,
            latest.SystemDiskIoRate?.WriteBytesPerSecond,
            ToDiskRows(latest.Disks),
            latest.SampledAtUtc);
        var samples = state.Trend
            .Select(static sample => new FurionSandboxHostTrendSampleRow(
                sample.SampledAtUtc,
                sample.CpuUsagePercent,
                sample.MemoryUsagePercent,
                sample.UsedMemoryBytes,
                sample.TotalMemoryBytes))
            .ToArray();
        var trend = new FurionSandboxHostTrendRow(
            (int)FurionSandboxHostMetricsSampler.SampleInterval.TotalSeconds,
            FurionSandboxHostMetricsSampler.Capacity,
            samples);
        return new FurionSandboxHostMonitorRow(systemInfo, applicationInfo, hardware, trend);
    }

    /// <summary>
    /// 读取带缓存的本机地址
    /// </summary>
    /// <param name="now">当前时刻</param>
    /// <returns>本机地址列表</returns>
    private IReadOnlyList<FurionSandboxHostLocalAddressRow> ReadLocalAddresses(DateTimeOffset now)
    {
        lock (_localAddressesGate)
        {
            if (_cachedLocalAddresses is not null && now < _localAddressesExpiresAtUtc)
            {
                return _cachedLocalAddresses;
            }

            _cachedLocalAddresses = FurionSandboxHostNetworkInspector.ReadLocalAddresses();
            _localAddressesExpiresAtUtc = now.Add(s_localAddressCacheDuration);
            return _cachedLocalAddresses;
        }
    }

    /// <summary>
    /// 解析操作系统名称
    /// </summary>
    /// <returns>操作系统名称</returns>
    private static string ResolveOperatingSystem()
    {
        if (OperatingSystem.IsLinux())
        {
            try
            {
                var name = FurionSandboxHostSystemParsers.ParseOsRelease(File.ReadAllText("/etc/os-release"));
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }
            }
            catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
            {
                _ = exception;
            }
        }

        var description = RuntimeInformation.OSDescription;
        return string.IsNullOrWhiteSpace(description) ? RuntimeInformation.OSArchitecture.ToString() : description;
    }

    /// <summary>
    /// 解析系统时区
    /// </summary>
    /// <returns>系统时区，无法定位时取本地时区</returns>
    private static TimeZoneInfo ResolveSystemTimeZone()
    {
        if (!OperatingSystem.IsWindows())
        {
            var id = ReadSystemTimeZoneId();
            if (id is not null)
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException or SecurityException)
                {
                    _ = exception;
                }
            }
        }

        return TimeZoneInfo.Local;
    }

    /// <summary>
    /// 读取 Linux 或 macOS 的系统时区标识
    /// </summary>
    /// <returns>时区标识，读取失败时为空</returns>
    private static string? ReadSystemTimeZoneId()
    {
        try
        {
            if (OperatingSystem.IsLinux() && File.Exists("/etc/timezone"))
            {
                var id = FurionSandboxHostSystemParsers.ParseEtcTimezone(File.ReadAllText("/etc/timezone"));
                if (!string.IsNullOrWhiteSpace(id))
                {
                    return id;
                }
            }

            var target = File.ResolveLinkTarget("/etc/localtime", returnFinalTarget: true);
            if (target is not null)
            {
                var id = FurionSandboxHostSystemParsers.ExtractZoneIdFromPath(target.FullName);
                if (!string.IsNullOrWhiteSpace(id))
                {
                    return id;
                }
            }
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            _ = exception;
        }

        return null;
    }

    /// <summary>
    /// 把时区转为响应行
    /// </summary>
    /// <param name="zone">时区</param>
    /// <param name="now">当前时刻</param>
    /// <returns>时区响应行</returns>
    private static FurionSandboxHostTimeZoneRow ToTimeZoneRow(TimeZoneInfo zone, DateTimeOffset now)
    {
        var offset = zone.GetUtcOffset(now);
        var absolute = offset.Duration();
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        var text = sign
            + absolute.Hours.ToString("00", CultureInfo.InvariantCulture)
            + ":"
            + absolute.Minutes.ToString("00", CultureInfo.InvariantCulture);
        return new FurionSandboxHostTimeZoneRow(zone.Id, zone.DisplayName, text);
    }

    /// <summary>
    /// 解析宿主应用版本
    /// </summary>
    /// <returns>应用版本文本</returns>
    private static string ResolveApplicationVersion()
    {
        var assembly = Assembly.GetEntryAssembly();
        var version = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(version))
        {
            return version;
        }

        version = assembly?.GetName().Version?.ToString();
        return string.IsNullOrWhiteSpace(version) ? "unknown" : version;
    }

    /// <summary>
    /// 解析宿主进程可执行文件路径
    /// </summary>
    /// <returns>可执行文件路径</returns>
    private static string ResolveApplicationPath()
    {
        var path = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(path))
        {
            return path;
        }

        var location = Assembly.GetEntryAssembly()?.Location;
        return string.IsNullOrWhiteSpace(location) ? AppContext.BaseDirectory : location;
    }

    /// <summary>
    /// 解析宿主进程启动时间
    /// </summary>
    /// <returns>进程启动时刻，读取失败时取当前时刻</returns>
    private DateTimeOffset ResolveProcessStartTimeUtc()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or Win32Exception)
        {
            _ = exception;
            return _timeProvider.GetUtcNow();
        }
    }

    /// <summary>
    /// 把磁盘读数转为响应行
    /// </summary>
    /// <param name="disks">磁盘读数</param>
    /// <returns>磁盘响应行列表</returns>
    private static IReadOnlyList<FurionSandboxHostDiskRow> ToDiskRows(IReadOnlyList<FurionSandboxHostDiskReading> disks)
    {
        var rows = new List<FurionSandboxHostDiskRow>();
        foreach (var disk in disks)
        {
            if (disk.TotalBytes <= 0)
            {
                continue;
            }

            var available = Math.Clamp(disk.AvailableBytes, 0, disk.TotalBytes);
            var used = disk.TotalBytes - available;
            var percent = Math.Round(used * 100d / disk.TotalBytes, 2, MidpointRounding.AwayFromZero);
            rows.Add(new FurionSandboxHostDiskRow(
                disk.Name,
                disk.MountPoint,
                disk.FileSystem,
                disk.DriveType,
                disk.TotalBytes,
                used,
                available,
                percent));
        }

        return rows.OrderBy(static row => row.MountPoint, StringComparer.Ordinal).ToArray();
    }
}
