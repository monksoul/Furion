// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel;
using System.Security;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// CPU 累计时间片
/// </summary>
/// <param name="TotalTicks">累计总时间片</param>
/// <param name="IdleTicks">累计空闲时间片</param>
internal readonly record struct FurionSandboxHostCpuTimes(long TotalTicks, long IdleTicks);

/// <summary>
/// 物理内存读数
/// </summary>
/// <param name="TotalBytes">物理内存总量字节数</param>
/// <param name="AvailableBytes">可用物理内存字节数</param>
internal readonly record struct FurionSandboxHostMemoryReading(long TotalBytes, long AvailableBytes);

/// <summary>
/// 系统磁盘 IO 累计读数
/// </summary>
/// <param name="ReadBytes">累计读取字节数</param>
/// <param name="WriteBytes">累计写入字节数</param>
internal readonly record struct FurionSandboxHostSystemDiskIoReading(long ReadBytes, long WriteBytes);

/// <summary>
/// 磁盘 IO 速率
/// </summary>
/// <param name="ReadBytesPerSecond">读取速率字节数</param>
/// <param name="WriteBytesPerSecond">写入速率字节数</param>
internal readonly record struct FurionSandboxHostDiskIoRate(double ReadBytesPerSecond, double WriteBytesPerSecond);

/// <summary>
/// Linux 挂载点信息
/// </summary>
/// <param name="FileSystem">文件系统类型</param>
/// <param name="Source">挂载源</param>
internal readonly record struct FurionSandboxHostLinuxMount(string FileSystem, string Source);

/// <summary>
/// 磁盘卷读数
/// </summary>
/// <param name="Name">卷名称</param>
/// <param name="MountPoint">挂载点</param>
/// <param name="FileSystem">文件系统格式</param>
/// <param name="DriveType">驱动器类型</param>
/// <param name="TotalBytes">卷总容量字节数</param>
/// <param name="AvailableBytes">卷可用字节数</param>
internal sealed record FurionSandboxHostDiskReading(
    string Name,
    string MountPoint,
    string FileSystem,
    string DriveType,
    long TotalBytes,
    long AvailableBytes);

/// <summary>
/// 宿主资源探针
/// </summary>
/// <remarks>
/// 读取失败返回空或空数组，不抛出平台异常。
/// </remarks>
internal interface IFurionSandboxHostResourceProbe
{
    /// <summary>
    /// 读取 CPU 累计时间片
    /// </summary>
    /// <returns>CPU 累计时间片，无法读取时为空</returns>
    FurionSandboxHostCpuTimes? ReadCpuTimes();

    /// <summary>
    /// 读取物理内存读数
    /// </summary>
    /// <returns>物理内存读数，无法读取时为空</returns>
    FurionSandboxHostMemoryReading? ReadMemory();

    /// <summary>
    /// 读取物理内核数
    /// </summary>
    /// <returns>物理内核数，无法读取时为空</returns>
    int? ReadPhysicalCoreCount();

    /// <summary>
    /// 读取宿主进程数
    /// </summary>
    /// <returns>宿主进程数，无法读取时为空</returns>
    int? ReadProcessCount();

    /// <summary>
    /// 读取系统磁盘 IO 累计读数
    /// </summary>
    /// <returns>系统磁盘 IO 累计读数，无法读取时为空</returns>
    FurionSandboxHostSystemDiskIoReading? ReadSystemDiskIo();

    /// <summary>
    /// 读取磁盘卷
    /// </summary>
    /// <returns>磁盘卷列表，无法读取时为空数组</returns>
    IReadOnlyList<FurionSandboxHostDiskReading> ReadDisks();

    /// <summary>
    /// 读取系统运行秒数
    /// </summary>
    /// <returns>系统已运行秒数，无法读取时为空</returns>
    double? ReadSystemUptimeSeconds();

    /// <summary>
    /// 读取内核版本
    /// </summary>
    /// <returns>内核版本文本，无法读取时为空</returns>
    string? ReadKernelVersion();
}

/// <summary>
/// 宿主资源探测异常判定
/// </summary>
internal static class FurionSandboxHostProbeFailures
{
    /// <summary>
    /// 判断是否为可降级的探测异常
    /// </summary>
    /// <param name="exception">捕获的异常</param>
    /// <returns>可降级时返回真</returns>
    internal static bool IsRecoverable(Exception exception) => exception is IOException
        or UnauthorizedAccessException
        or NotSupportedException
        or DllNotFoundException
        or EntryPointNotFoundException
        or InvalidOperationException
        or FormatException
        or OverflowException
        or Win32Exception
        or SecurityException;
}
