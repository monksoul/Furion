// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 宿主时区信息
/// </summary>
/// <param name="Id">时区标识</param>
/// <param name="DisplayName">时区显示名</param>
/// <param name="UtcOffset">相对 UTC 的偏移</param>
public sealed record FurionSandboxHostTimeZoneRow(string Id, string DisplayName, string UtcOffset);

/// <summary>
/// 宿主系统信息
/// </summary>
/// <param name="OperatingSystem">操作系统名称</param>
/// <param name="Architecture">操作系统架构</param>
/// <param name="HostName">主机名</param>
/// <param name="Is64BitOperatingSystem">操作系统是否为 64 位</param>
/// <param name="Environment">宿主环境名</param>
/// <param name="DotNetVersion">.NET 版本号</param>
/// <param name="Runtime">运行时描述</param>
/// <param name="RuntimeIdentifier">运行时标识</param>
/// <param name="UptimeSeconds">系统已运行秒数，无法读取时为空</param>
/// <param name="KernelVersion">内核版本，无法读取时为空</param>
/// <param name="TimeZone">系统时区</param>
public sealed record FurionSandboxHostSystemInfoRow(
    string OperatingSystem,
    string Architecture,
    string HostName,
    bool Is64BitOperatingSystem,
    string Environment,
    string DotNetVersion,
    string Runtime,
    string RuntimeIdentifier,
    double? UptimeSeconds,
    string? KernelVersion,
    FurionSandboxHostTimeZoneRow TimeZone);

/// <summary>
/// 宿主本机地址
/// </summary>
/// <param name="Address">IP 地址文本</param>
/// <param name="Family">地址族</param>
/// <param name="InterfaceName">网络接口名</param>
/// <param name="IsLoopback">是否为环回地址</param>
public sealed record FurionSandboxHostLocalAddressRow(string Address, string Family, string InterfaceName, bool IsLoopback);

/// <summary>
/// 宿主应用信息
/// </summary>
/// <param name="Version">宿主应用版本</param>
/// <param name="ProcessPath">宿主进程可执行文件路径</param>
/// <param name="BaseDirectory">宿主应用基目录</param>
/// <param name="StartedAtUtc">进程启动时刻</param>
/// <param name="UptimeSeconds">进程已运行秒数</param>
/// <param name="ProcessId">宿主进程 PID</param>
/// <param name="ProcessCpuUsagePercent">宿主进程 CPU 使用率百分比，尚未完成两次采样时为空</param>
/// <param name="ProcessWorkingSetBytes">宿主进程工作集字节数，无法读取时为空</param>
/// <param name="ProcessDiskReadBytesPerSecond">宿主进程磁盘读取速率，尚未完成两次采样时为空</param>
/// <param name="ProcessDiskWriteBytesPerSecond">宿主进程磁盘写入速率，尚未完成两次采样时为空</param>
/// <param name="LocalAddresses">本机网络地址</param>
/// <param name="ListeningAddresses">监听地址</param>
/// <param name="TimeZone">应用时区</param>
public sealed record FurionSandboxHostApplicationInfoRow(
    string Version,
    string ProcessPath,
    string BaseDirectory,
    DateTimeOffset StartedAtUtc,
    double UptimeSeconds,
    int ProcessId,
    double? ProcessCpuUsagePercent,
    long? ProcessWorkingSetBytes,
    double? ProcessDiskReadBytesPerSecond,
    double? ProcessDiskWriteBytesPerSecond,
    IReadOnlyList<FurionSandboxHostLocalAddressRow> LocalAddresses,
    IReadOnlyList<string> ListeningAddresses,
    FurionSandboxHostTimeZoneRow TimeZone);

/// <summary>
/// 宿主磁盘卷信息
/// </summary>
/// <param name="Name">卷名称</param>
/// <param name="MountPoint">挂载点</param>
/// <param name="FileSystem">文件系统格式</param>
/// <param name="DriveType">驱动器类型</param>
/// <param name="TotalBytes">卷总容量字节数</param>
/// <param name="UsedBytes">已使用字节数</param>
/// <param name="AvailableBytes">可用字节数</param>
/// <param name="UsagePercent">使用率百分比</param>
public sealed record FurionSandboxHostDiskRow(
    string Name,
    string MountPoint,
    string FileSystem,
    string DriveType,
    long TotalBytes,
    long UsedBytes,
    long AvailableBytes,
    double UsagePercent);

/// <summary>
/// 宿主硬件资源快照
/// </summary>
/// <remarks>
/// 无法读取的指标为空，不编造数值。
/// 磁盘使用率按总量减可用量计算。
/// </remarks>
/// <param name="LogicalProcessors">逻辑处理器数</param>
/// <param name="PhysicalCores">物理内核数，无法读取时为空</param>
/// <param name="ProcessCount">宿主进程数，无法读取时为空</param>
/// <param name="TotalMemoryBytes">物理内存总量字节数，无法读取时为空</param>
/// <param name="UsedMemoryBytes">已用物理内存字节数，无法读取时为空</param>
/// <param name="AvailableMemoryBytes">可用物理内存字节数，无法读取时为空</param>
/// <param name="MemoryUsagePercent">内存使用率百分比，无法读取时为空</param>
/// <param name="CpuUsagePercent">CPU 使用率百分比，尚未完成两次采样时为空</param>
/// <param name="DiskReadBytesPerSecond">系统磁盘读取速率，尚未完成两次采样时为空</param>
/// <param name="DiskWriteBytesPerSecond">系统磁盘写入速率，尚未完成两次采样时为空</param>
/// <param name="Disks">磁盘卷列表</param>
/// <param name="SampledAtUtc">采样时刻</param>
public sealed record FurionSandboxHostHardwareInfoRow(
    int LogicalProcessors,
    int? PhysicalCores,
    int? ProcessCount,
    long? TotalMemoryBytes,
    long? UsedMemoryBytes,
    long? AvailableMemoryBytes,
    double? MemoryUsagePercent,
    double? CpuUsagePercent,
    double? DiskReadBytesPerSecond,
    double? DiskWriteBytesPerSecond,
    IReadOnlyList<FurionSandboxHostDiskRow> Disks,
    DateTimeOffset SampledAtUtc);

/// <summary>
/// 宿主采样趋势点
/// </summary>
/// <param name="TimestampUtc">采样时刻</param>
/// <param name="CpuUsagePercent">CPU 使用率百分比</param>
/// <param name="MemoryUsagePercent">内存使用率百分比</param>
/// <param name="MemoryUsedBytes">已用物理内存字节数</param>
/// <param name="MemoryTotalBytes">物理内存总量字节数</param>
public sealed record FurionSandboxHostTrendSampleRow(
    DateTimeOffset TimestampUtc,
    double? CpuUsagePercent,
    double? MemoryUsagePercent,
    long? MemoryUsedBytes,
    long? MemoryTotalBytes);

/// <summary>
/// 宿主采样趋势
/// </summary>
/// <param name="IntervalSeconds">采样间隔秒数</param>
/// <param name="Capacity">最多保留的采样点数</param>
/// <param name="Samples">采样点，按时间从旧到新排列</param>
public sealed record FurionSandboxHostTrendRow(int IntervalSeconds, int Capacity, IReadOnlyList<FurionSandboxHostTrendSampleRow> Samples);

/// <summary>
/// 宿主监控快照
/// </summary>
/// <param name="SystemInfo">系统信息</param>
/// <param name="ApplicationInfo">应用信息</param>
/// <param name="Hardware">硬件资源</param>
/// <param name="Trend">采样趋势</param>
public sealed record FurionSandboxHostMonitorRow(
    FurionSandboxHostSystemInfoRow SystemInfo,
    FurionSandboxHostApplicationInfoRow ApplicationInfo,
    FurionSandboxHostHardwareInfoRow Hardware,
    FurionSandboxHostTrendRow Trend);
