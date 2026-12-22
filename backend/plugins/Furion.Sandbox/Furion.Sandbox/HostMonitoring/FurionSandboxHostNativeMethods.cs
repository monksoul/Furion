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
    /// macOS UTF-8 字符串编码
    /// </summary>
    internal const uint MacCfStringEncodingUtf8 = 0x08000100;

    /// <summary>
    /// macOS 64 位有符号数字类型
    /// </summary>
    internal const int MacCfNumberSInt64Type = 4;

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
    /// 获取系统性能信息
    /// </summary>
    /// <param name="information">性能信息缓冲区</param>
    /// <param name="size">结构体字节数</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("psapi.dll", EntryPoint = "GetPerformanceInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetPerformanceInfo(ref FurionSandboxHostPerformanceInformation information, uint size);

    /// <summary>
    /// 打开性能计数器查询
    /// </summary>
    /// <param name="dataSource">数据源，空时取本机</param>
    /// <param name="userData">用户数据，空指针</param>
    /// <param name="query">查询句柄</param>
    /// <returns>零表示成功</returns>
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    /// <summary>
    /// 向查询添加英文计数器
    /// </summary>
    /// <param name="query">查询句柄</param>
    /// <param name="counterPath">英文计数器路径</param>
    /// <param name="userData">用户数据，空指针</param>
    /// <param name="counter">计数器句柄</param>
    /// <returns>零表示成功</returns>
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int PdhAddEnglishCounter(IntPtr query, string counterPath, IntPtr userData, out IntPtr counter);

    /// <summary>
    /// 采集查询内全部计数器
    /// </summary>
    /// <param name="query">查询句柄</param>
    /// <returns>零表示成功</returns>
    [DllImport("pdh.dll", SetLastError = true)]
    internal static extern int PdhCollectQueryData(IntPtr query);

    /// <summary>
    /// 读取计数器原始值
    /// </summary>
    /// <param name="counter">计数器句柄</param>
    /// <param name="counterType">计数器类型</param>
    /// <param name="rawValue">原始值</param>
    /// <returns>零表示成功</returns>
    [DllImport("pdh.dll", SetLastError = true)]
    internal static extern int PdhGetRawCounterValue(IntPtr counter, out uint counterType, out FurionSandboxHostPdhRawCounter rawValue);

    /// <summary>
    /// 关闭性能计数器查询
    /// </summary>
    /// <param name="query">查询句柄</param>
    /// <returns>零表示成功</returns>
    [DllImport("pdh.dll", SetLastError = true)]
    internal static extern int PdhCloseQuery(IntPtr query);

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

    /// <summary>
    /// 创建 CoreFoundation 字符串
    /// </summary>
    /// <param name="allocator">分配器，空指针时取默认分配器</param>
    /// <param name="value">UTF-8 字符串</param>
    /// <param name="encoding">字符串编码</param>
    /// <returns>字符串引用，失败时为空指针</returns>
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", EntryPoint = "CFStringCreateWithCString")]
    internal static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, uint encoding);

    /// <summary>
    /// 释放 CoreFoundation 对象
    /// </summary>
    /// <param name="reference">对象引用</param>
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", EntryPoint = "CFRelease")]
    internal static extern void CFRelease(IntPtr reference);

    /// <summary>
    /// 读取字典中的值
    /// </summary>
    /// <param name="dictionary">字典引用</param>
    /// <param name="key">键引用</param>
    /// <returns>值引用，缺失时为空指针</returns>
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", EntryPoint = "CFDictionaryGetValue")]
    internal static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);

    /// <summary>
    /// 读取数字的值
    /// </summary>
    /// <param name="number">数字引用</param>
    /// <param name="numberType">目标数字类型</param>
    /// <param name="value">转换后的值</param>
    /// <returns>转换成功返回真</returns>
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", EntryPoint = "CFNumberGetValue")]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool CFNumberGetValue(IntPtr number, int numberType, out long value);

    /// <summary>
    /// 读取对象类型标识
    /// </summary>
    /// <param name="reference">对象引用</param>
    /// <returns>类型标识</returns>
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", EntryPoint = "CFGetTypeID")]
    internal static extern nuint CFGetTypeID(IntPtr reference);

    /// <summary>
    /// 读取字典类型标识
    /// </summary>
    /// <returns>类型标识</returns>
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", EntryPoint = "CFDictionaryGetTypeID")]
    internal static extern nuint CFDictionaryGetTypeID();

    /// <summary>
    /// 读取数字类型标识
    /// </summary>
    /// <returns>类型标识</returns>
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", EntryPoint = "CFNumberGetTypeID")]
    internal static extern nuint CFNumberGetTypeID();

    /// <summary>
    /// 创建服务匹配字典
    /// </summary>
    /// <param name="className">服务类名</param>
    /// <returns>匹配字典引用，失败时为空指针</returns>
    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit", EntryPoint = "IOServiceMatching")]
    internal static extern IntPtr IOServiceMatching([MarshalAs(UnmanagedType.LPUTF8Str)] string className);

    /// <summary>
    /// 获取匹配的服务迭代器
    /// </summary>
    /// <param name="mainPort">主端口，零表示默认端口</param>
    /// <param name="matching">匹配字典引用</param>
    /// <param name="iterator">服务迭代器</param>
    /// <returns>零表示成功</returns>
    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit", EntryPoint = "IOServiceGetMatchingServices")]
    internal static extern int IOServiceGetMatchingServices(uint mainPort, IntPtr matching, out uint iterator);

    /// <summary>
    /// 读取下一个服务
    /// </summary>
    /// <param name="iterator">服务迭代器</param>
    /// <returns>服务引用，耗尽时为零</returns>
    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit", EntryPoint = "IOIteratorNext")]
    internal static extern uint IOIteratorNext(uint iterator);

    /// <summary>
    /// 释放 IOKit 对象
    /// </summary>
    /// <param name="objectReference">对象引用</param>
    /// <returns>零表示成功</returns>
    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit", EntryPoint = "IOObjectRelease")]
    internal static extern int IOObjectRelease(uint objectReference);

    /// <summary>
    /// 读取服务属性
    /// </summary>
    /// <param name="entry">服务引用</param>
    /// <param name="key">属性键引用</param>
    /// <param name="allocator">分配器，空指针时取默认分配器</param>
    /// <param name="options">选项，零表示默认</param>
    /// <returns>属性引用，缺失时为空指针</returns>
    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit", EntryPoint = "IORegistryEntryCreateCFProperty")]
    internal static extern IntPtr IORegistryEntryCreateCFProperty(uint entry, IntPtr key, IntPtr allocator, uint options);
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

/// <summary>
/// 性能计数器原始值
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FurionSandboxHostPdhRawCounter
{
    /// <summary>
    /// 计数器状态
    /// </summary>
    public int CStatus;

    /// <summary>
    /// 采样时间戳
    /// </summary>
    public long TimeStamp;

    /// <summary>
    /// 第一值
    /// </summary>
    public long FirstValue;

    /// <summary>
    /// 第二值
    /// </summary>
    public long SecondValue;

    /// <summary>
    /// 多计数
    /// </summary>
    public int MultiCount;
}
