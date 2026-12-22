// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程磁盘 IO 读数器的跨平台实现
/// </summary>
/// <remarks>
/// Windows 调用系统进程 IO 计数器，Linux 读取 proc 的进程 IO 文件，macOS 读取进程资源用量。
/// 平台不提供接口、进程已退出或读数失败时返回假，不抛出异常。
/// </remarks>
internal sealed class FurionProcessIoProbe : IFurionProcessIoObservation
{
    /// <summary>
    /// macOS 资源用量信息类型，含磁盘 IO 字段
    /// </summary>
    private const int RusageInfoV4 = 4;

    /// <summary>
    /// macOS 资源用量缓冲区字节数
    /// </summary>
    private const int MacRusageBufferBytes = 512;

    /// <summary>
    /// macOS 资源用量里累计读取字节数的偏移
    /// </summary>
    private const int MacDiskReadOffset = 144;

    /// <summary>
    /// macOS 资源用量里累计写入字节数的偏移
    /// </summary>
    private const int MacDiskWriteOffset = MacDiskReadOffset + sizeof(ulong);

    /// <summary>
    /// 读取指定进程的累计磁盘 IO
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <param name="reading">累计读数，读取失败时为零</param>
    /// <returns>读取成功返回真</returns>
    public bool TryRead(int processId, out FurionProcessIoReading reading)
    {
        reading = default;
        if (processId <= 0)
        {
            return false;
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                return TryReadWindows(processId, out reading);
            }

            if (OperatingSystem.IsLinux())
            {
                return TryReadLinux(processId, out reading);
            }

            return OperatingSystem.IsMacOS() && TryReadMacOS(processId, out reading);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// 读取当前进程的累计磁盘 IO
    /// </summary>
    /// <param name="reading">累计读数，读取失败时为零</param>
    /// <returns>读取成功返回真</returns>
    public bool TryReadCurrentProcess(out FurionProcessIoReading reading) => TryRead(Environment.ProcessId, out reading);

    /// <summary>
    /// 读取 Windows 进程的 IO 计数器
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <param name="reading">累计读数</param>
    /// <returns>读取成功返回真</returns>
    private static bool TryReadWindows(int processId, out FurionProcessIoReading reading)
    {
        reading = default;
        using var process = Process.GetProcessById(processId);
        var counters = new FurionWindowsIoCounters
        {
            Size = (uint)Marshal.SizeOf<FurionWindowsIoCounters>()
        };
        if (!FurionProcessIoNativeMethods.GetProcessIoCounters(process.Handle, ref counters))
        {
            return false;
        }

        reading = new FurionProcessIoReading(ToInt64(counters.ReadTransferCount), ToInt64(counters.WriteTransferCount));
        return true;
    }

    /// <summary>
    /// 读取 Linux 进程的 IO 文件
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <param name="reading">累计读数</param>
    /// <returns>读取成功返回真</returns>
    private static bool TryReadLinux(int processId, out FurionProcessIoReading reading)
    {
        reading = default;
        var path = Path.Combine("/proc", processId.ToString(CultureInfo.InvariantCulture), "io");
        long readBytes = 0;
        long writeBytes = 0;
        var hasRead = false;
        var hasWrite = false;
        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith("read_bytes:", StringComparison.Ordinal)
                && long.TryParse(line.AsSpan("read_bytes:".Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsedRead))
            {
                readBytes = parsedRead;
                hasRead = true;
            }
            else if (line.StartsWith("write_bytes:", StringComparison.Ordinal)
                && long.TryParse(line.AsSpan("write_bytes:".Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsedWrite))
            {
                writeBytes = parsedWrite;
                hasWrite = true;
            }

            if (hasRead && hasWrite)
            {
                break;
            }
        }

        if (!hasRead || !hasWrite)
        {
            return false;
        }

        reading = new FurionProcessIoReading(readBytes, writeBytes);
        return true;
    }

    /// <summary>
    /// 读取 macOS 进程的资源用量
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <param name="reading">累计读数</param>
    /// <returns>读取成功返回真</returns>
    private static bool TryReadMacOS(int processId, out FurionProcessIoReading reading)
    {
        reading = default;
        var buffer = Marshal.AllocHGlobal(MacRusageBufferBytes);
        try
        {
            for (var index = 0; index < MacRusageBufferBytes; index++)
            {
                Marshal.WriteByte(buffer, index, 0);
            }

            if (FurionProcessIoNativeMethods.ProcPidRusage(processId, RusageInfoV4, buffer, MacRusageBufferBytes) != 0)
            {
                return false;
            }

            reading = new FurionProcessIoReading(
                ToInt64(unchecked((ulong)Marshal.ReadInt64(buffer, MacDiskReadOffset))),
                ToInt64(unchecked((ulong)Marshal.ReadInt64(buffer, MacDiskWriteOffset))));
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 把无符号计数器转成有符号字节数
    /// </summary>
    /// <param name="value">无符号计数</param>
    /// <returns>有符号字节数，超过上限时取上限</returns>
    private static long ToInt64(ulong value) => value > long.MaxValue ? long.MaxValue : (long)value;
}
