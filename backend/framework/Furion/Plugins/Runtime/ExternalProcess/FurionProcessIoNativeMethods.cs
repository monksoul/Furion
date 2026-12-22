// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程磁盘 IO 读数的原生平台入口
/// </summary>
/// <remarks>
/// 只在对应平台的方法路径中调用。
/// 失败由调用方按返回值判定，不抛出异常。
/// </remarks>
internal static class FurionProcessIoNativeMethods
{
    /// <summary>
    /// 读取 Windows 进程的 IO 计数器
    /// </summary>
    /// <param name="process">进程句柄</param>
    /// <param name="counters">IO 计数器缓冲区</param>
    /// <returns>调用成功返回真</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetProcessIoCounters(IntPtr process, ref FurionWindowsIoCounters counters);

    /// <summary>
    /// 读取 macOS 进程的资源用量
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <param name="flavor">资源用量信息类型</param>
    /// <param name="info">资源用量缓冲区</param>
    /// <param name="size">缓冲区字节数</param>
    /// <returns>零表示成功</returns>
    [DllImport("libSystem.B.dylib", EntryPoint = "proc_pid_rusage")]
    internal static extern int ProcPidRusage(int processId, int flavor, IntPtr info, int size);
}

/// <summary>
/// Windows 进程 IO 计数器
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FurionWindowsIoCounters
{
    /// <summary>
    /// 结构体字节数
    /// </summary>
    public uint Size;

    /// <summary>
    /// 读操作次数
    /// </summary>
    public ulong ReadOperationCount;

    /// <summary>
    /// 写操作次数
    /// </summary>
    public ulong WriteOperationCount;

    /// <summary>
    /// 其他操作次数
    /// </summary>
    public ulong OtherOperationCount;

    /// <summary>
    /// 累计读取字节数
    /// </summary>
    public ulong ReadTransferCount;

    /// <summary>
    /// 累计写入字节数
    /// </summary>
    public ulong WriteTransferCount;

    /// <summary>
    /// 其他传输字节数
    /// </summary>
    public ulong OtherTransferCount;
}
