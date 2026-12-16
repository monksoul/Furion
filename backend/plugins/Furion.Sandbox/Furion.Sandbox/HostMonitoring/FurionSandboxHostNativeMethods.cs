// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.InteropServices;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主监控的原生平台入口
/// </summary>
/// <remarks>
/// 只在对应平台的方法路径中调用。
/// 返回值与缓冲区由调用方校验，失败时不抛出异常。
/// </remarks>
internal static class FurionSandboxHostNativeMethods
{
    /// <summary>
    /// 处理器核心关系类型
    /// </summary>
    internal const int RelationProcessorCore = 0;

    /// <summary>
    /// macOS CPU 负载信息类型
    /// </summary>
    internal const int HostCpuLoadInfo = 3;

    /// <summary>
    /// macOS 虚拟机统计信息类型
    /// </summary>
    internal const int HostVmInfo64 = 4;

    /// <summary>
    /// 获取系统时间
    /// </summary>
    /// <param name="idleTime">空闲时间</param>
    /// <param name="kernelTime">内核时间，含空闲时间</param>
    /// <param name="userTime">用户时间</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSystemTimes(out FurionSandboxHostFileTime idleTime, out FurionSandboxHostFileTime kernelTime, out FurionSandboxHostFileTime userTime);

    /// <summary>
    /// 获取物理内存状态
    /// </summary>
    /// <param name="buffer">内存状态缓冲区</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GlobalMemoryStatusEx(ref FurionSandboxHostMemoryStatusEx buffer);

    /// <summary>
    /// 获取逻辑处理器关系信息
    /// </summary>
    /// <param name="relationshipType">关系类型</param>
    /// <param name="buffer">输出缓冲区，空指针时返回所需字节数</param>
    /// <param name="returnedLength">所需或已返回字节数</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint returnedLength);

    /// <summary>
    /// 获取当前进程的伪句柄
    /// </summary>
    /// <returns>当前进程伪句柄</returns>
    [DllImport("kernel32.dll")]
    internal static extern IntPtr GetCurrentProcess();

    /// <summary>
    /// 获取进程累计运行时间
    /// </summary>
    /// <param name="process">进程句柄</param>
    /// <param name="creationTime">创建时间</param>
    /// <param name="exitTime">退出时间</param>
    /// <param name="kernelTime">内核时间</param>
    /// <param name="userTime">用户时间</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetProcessTimes(IntPtr process, out FurionSandboxHostFileTime creationTime, out FurionSandboxHostFileTime exitTime, out FurionSandboxHostFileTime kernelTime, out FurionSandboxHostFileTime userTime);

    /// <summary>
    /// 获取进程内存计数
    /// </summary>
    /// <param name="process">进程句柄</param>
    /// <param name="counters">内存计数器缓冲区</param>
    /// <param name="size">结构体字节数</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool K32GetProcessMemoryInfo(IntPtr process, out FurionSandboxHostProcessMemoryCounters counters, uint size);

    /// <summary>
    /// 获取系统性能信息
    /// </summary>
    /// <param name="information">性能信息缓冲区</param>
    /// <param name="size">结构体字节数</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("psapi.dll", EntryPoint = "GetPerformanceInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetPerformanceInfo(ref FurionSandboxHostPerformanceInformation information, uint size);

    /// <summary>
    /// 获取当前任务的主机端口
    /// </summary>
    /// <returns>主机端口</returns>
    [DllImport("libSystem.B.dylib")]
    internal static extern uint mach_host_self();

    /// <summary>
    /// 获取主机统计信息
    /// </summary>
    /// <param name="hostPriv">主机端口</param>
    /// <param name="flavor">统计类型</param>
    /// <param name="info">统计结果</param>
    /// <param name="count">结果字段数</param>
    /// <returns>零表示成功</returns>
    [DllImport("libSystem.B.dylib")]
    internal static extern int host_statistics(uint hostPriv, int flavor, out FurionSandboxHostCpuLoadInfo info, ref uint count);

    /// <summary>
    /// 获取 64 位主机统计信息
    /// </summary>
    /// <param name="hostPriv">主机端口</param>
    /// <param name="flavor">统计类型</param>
    /// <param name="info">统计结果缓冲区</param>
    /// <param name="count">结果字段数</param>
    /// <returns>零表示成功</returns>
    [DllImport("libSystem.B.dylib")]
    internal static extern int host_statistics64(uint hostPriv, int flavor, IntPtr info, ref uint count);

    /// <summary>
    /// 读取 sysctl 名称对应的值
    /// </summary>
    /// <param name="name">sysctl 名称</param>
    /// <param name="oldp">值缓冲区</param>
    /// <param name="oldlenp">值缓冲区字节数</param>
    /// <param name="newp">新值缓冲区，读取时为空指针</param>
    /// <param name="newlen">新值字节数，读取时为零</param>
    /// <returns>零表示成功</returns>
    [DllImport("libSystem.B.dylib", SetLastError = true)]
    internal static extern int sysctlbyname([MarshalAs(UnmanagedType.LPUTF8Str)] string name, IntPtr oldp, ref nuint oldlenp, IntPtr newp, nuint newlen);
}

/// <summary>
/// Windows 文件时间
/// </summary>
internal struct FurionSandboxHostFileTime
{
    /// <summary>
    /// 低 32 位
    /// </summary>
    public uint LowDateTime;

    /// <summary>
    /// 高 32 位
    /// </summary>
    public uint HighDateTime;
}

/// <summary>
/// Windows 内存状态
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FurionSandboxHostMemoryStatusEx
{
    /// <summary>
    /// 结构体字节数
    /// </summary>
    public uint Length;

    /// <summary>
    /// 内存负载百分比
    /// </summary>
    public uint MemoryLoad;

    /// <summary>
    /// 物理内存总量字节数
    /// </summary>
    public ulong TotalPhysicalBytes;

    /// <summary>
    /// 可用物理内存字节数
    /// </summary>
    public ulong AvailablePhysicalBytes;

    /// <summary>
    /// 页面文件总量字节数
    /// </summary>
    public ulong TotalPageFileBytes;

    /// <summary>
    /// 可用页面文件字节数
    /// </summary>
    public ulong AvailablePageFileBytes;

    /// <summary>
    /// 虚拟地址空间总量字节数
    /// </summary>
    public ulong TotalVirtualBytes;

    /// <summary>
    /// 可用虚拟地址空间字节数
    /// </summary>
    public ulong AvailableVirtualBytes;

    /// <summary>
    /// 扩展虚拟地址空间字节数
    /// </summary>
    public ulong AvailableExtendedVirtualBytes;
}

/// <summary>
/// Windows 进程内存计数
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FurionSandboxHostProcessMemoryCounters
{
    /// <summary>
    /// 结构体字节数
    /// </summary>
    public uint Size;

    /// <summary>
    /// 页面错误数
    /// </summary>
    public uint PageFaultCount;

    /// <summary>
    /// 峰值工作集字节数
    /// </summary>
    public nuint PeakWorkingSetSize;

    /// <summary>
    /// 工作集字节数
    /// </summary>
    public nuint WorkingSetSize;

    /// <summary>
    /// 分页池配额峰值字节数
    /// </summary>
    public nuint QuotaPeakPagedPoolUsage;

    /// <summary>
    /// 分页池配额字节数
    /// </summary>
    public nuint QuotaPagedPoolUsage;

    /// <summary>
    /// 非分页池配额峰值字节数
    /// </summary>
    public nuint QuotaPeakNonPagedPoolUsage;

    /// <summary>
    /// 非分页池配额字节数
    /// </summary>
    public nuint QuotaNonPagedPoolUsage;

    /// <summary>
    /// 页面文件字节数
    /// </summary>
    public nuint PagefileUsage;

    /// <summary>
    /// 页面文件峰值字节数
    /// </summary>
    public nuint PeakPagefileUsage;
}

/// <summary>
/// Windows 系统性能信息
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FurionSandboxHostPerformanceInformation
{
    /// <summary>
    /// 结构体字节数
    /// </summary>
    public uint Size;

    /// <summary>
    /// 已提交内存字节数
    /// </summary>
    public nuint CommitTotal;

    /// <summary>
    /// 提交上限字节数
    /// </summary>
    public nuint CommitLimit;

    /// <summary>
    /// 提交峰值字节数
    /// </summary>
    public nuint CommitPeak;

    /// <summary>
    /// 物理内存总量字节数
    /// </summary>
    public nuint PhysicalTotal;

    /// <summary>
    /// 可用物理内存字节数
    /// </summary>
    public nuint PhysicalAvailable;

    /// <summary>
    /// 系统缓存字节数
    /// </summary>
    public nuint SystemCache;

    /// <summary>
    /// 内核内存总量字节数
    /// </summary>
    public nuint KernelTotal;

    /// <summary>
    /// 可分页内核内存字节数
    /// </summary>
    public nuint KernelPaged;

    /// <summary>
    /// 不可分页内核内存字节数
    /// </summary>
    public nuint KernelNonpaged;

    /// <summary>
    /// 页大小字节数
    /// </summary>
    public nuint PageSize;

    /// <summary>
    /// 句柄数
    /// </summary>
    public uint HandleCount;

    /// <summary>
    /// 进程数
    /// </summary>
    public uint ProcessCount;

    /// <summary>
    /// 线程数
    /// </summary>
    public uint ThreadCount;
}

/// <summary>
/// macOS CPU 负载时间片
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FurionSandboxHostCpuLoadInfo
{
    /// <summary>
    /// 用户态时间片
    /// </summary>
    public uint UserTicks;

    /// <summary>
    /// 内核态时间片
    /// </summary>
    public uint SystemTicks;

    /// <summary>
    /// 空闲时间片
    /// </summary>
    public uint IdleTicks;

    /// <summary>
    /// 低优先级用户态时间片
    /// </summary>
    public uint NiceTicks;
}
