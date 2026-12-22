// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主资源探针的跨平台实现
/// </summary>
/// <remarks>
/// Windows 走系统调用，Linux 读 /proc 与 sysfs，macOS 走系统统计与 sysctl。
/// 任一指标读取失败返回空，由上层展示不可用。
/// </remarks>
internal sealed class FurionSandboxHostResourceProbe : IFurionSandboxHostResourceProbe
{
    /// <summary>
    /// 最多返回的磁盘卷数
    /// </summary>
    private const int MaxDisks = 32;

    /// <summary>
    /// macOS 虚拟机统计缓冲区字节数
    /// </summary>
    private const int MacVmStatisticsBufferBytes = 512;

    /// <summary>
    /// macOS 主机端口缓存
    /// </summary>
    private static readonly Lazy<uint> s_macHostPort = new(
        static () => FurionSandboxHostNativeMethods.mach_host_self(),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <inheritdoc />
    public FurionSandboxHostCpuTimes? ReadCpuTimes()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return ReadWindowsCpuTimes();
            }

            if (OperatingSystem.IsLinux())
            {
                return FurionSandboxHostSystemParsers.ParseProcStat(File.ReadAllText("/proc/stat"));
            }

            return OperatingSystem.IsMacOS() ? ReadMacCpuTimes() : null;
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public FurionSandboxHostMemoryReading? ReadMemory()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return ReadWindowsMemory();
            }

            if (OperatingSystem.IsLinux())
            {
                return FurionSandboxHostSystemParsers.ParseProcMemInfo(File.ReadAllText("/proc/meminfo"));
            }

            return OperatingSystem.IsMacOS() ? ReadMacMemory() : null;
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public double? ReadSystemUptimeSeconds()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return Math.Round(Math.Max(0, Environment.TickCount64) / 1000d, 2, MidpointRounding.AwayFromZero);
            }

            if (OperatingSystem.IsLinux())
            {
                return FurionSandboxHostSystemParsers.ParseProcUptime(File.ReadAllText("/proc/uptime"));
            }

            return OperatingSystem.IsMacOS() ? ReadMacSystemUptimeSeconds() : null;
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public string? ReadKernelVersion()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var version = Environment.OSVersion.Version;
                return $"{version.Major}.{version.Minor}.{version.Build}";
            }

            if (OperatingSystem.IsLinux())
            {
                var kernelVersion = File.ReadAllText("/proc/sys/kernel/osrelease").Trim();
                return kernelVersion.Length > 0 ? kernelVersion : null;
            }

            return OperatingSystem.IsMacOS() ? ReadMacString("kern.osrelease") : null;
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public int? ReadPhysicalCoreCount()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return ReadWindowsPhysicalCoreCount();
            }

            if (OperatingSystem.IsLinux())
            {
                return FurionSandboxHostSystemParsers.ParseProcCpuInfoPhysicalCores(File.ReadAllText("/proc/cpuinfo"))
                    ?? ReadLinuxSysfsPhysicalCoreCount();
            }

            return OperatingSystem.IsMacOS() ? ReadMacInt32("hw.physicalcpu") : null;
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public int? ReadProcessCount()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return ReadWindowsProcessCount();
            }

            if (OperatingSystem.IsLinux())
            {
                return ReadLinuxProcessCount();
            }

            return ReadGenericProcessCount();
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public FurionSandboxHostSystemDiskIoReading? ReadSystemDiskIo()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return ReadWindowsSystemDiskIo();
            }

            if (OperatingSystem.IsLinux())
            {
                return FurionSandboxHostSystemParsers.ParseLinuxDiskStats(File.ReadAllText("/proc/diskstats"));
            }

            return null;
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionSandboxHostDiskReading> ReadDisks()
    {
        try
        {
            var linuxMounts = OperatingSystem.IsLinux() ? TryReadLinuxMounts() : null;
            var candidates = new List<(FurionSandboxHostDiskReading Row, string Key)>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                var key = ResolveDiskKey(drive, linuxMounts);
                if (key is null)
                {
                    continue;
                }

                if (TryReadDrive(drive) is { } row)
                {
                    candidates.Add((row, key));
                }
            }

            var unique = new Dictionary<string, FurionSandboxHostDiskReading>(StringComparer.Ordinal);
            foreach (var candidate in candidates)
            {
                if (!unique.TryGetValue(candidate.Key, out var existing)
                    || (candidate.Row.MountPoint == "/" && existing.MountPoint != "/")
                    || (candidate.Row.MountPoint != "/"
                        && existing.MountPoint != "/"
                        && candidate.Row.MountPoint.Length < existing.MountPoint.Length))
                {
                    unique[candidate.Key] = candidate.Row;
                }
            }

            return unique.Values
                .OrderBy(static row => row.MountPoint, StringComparer.Ordinal)
                .Take(MaxDisks)
                .ToArray();
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return [];
        }
    }

    /// <summary>
    /// 读取 Windows 进程数
    /// </summary>
    /// <returns>进程数，快照失败时为空</returns>
    private static int? ReadWindowsProcessCount()
    {
        var information = new FurionSandboxHostPerformanceInformation
        {
            Size = (uint)Marshal.SizeOf<FurionSandboxHostPerformanceInformation>()
        };
        if (!FurionSandboxHostNativeMethods.GetPerformanceInfo(ref information, information.Size))
        {
            return null;
        }

        return (int)information.ProcessCount;
    }

    /// <summary>
    /// 读取 Linux 进程数
    /// </summary>
    /// <returns>进程数</returns>
    private static int ReadLinuxProcessCount()
    {
        var count = 0;
        foreach (var directory in Directory.EnumerateDirectories("/proc"))
        {
            if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 读取通用进程数
    /// </summary>
    /// <returns>进程数</returns>
    private static int ReadGenericProcessCount()
    {
        var processes = Process.GetProcesses();
        try
        {
            return processes.Length;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    /// <summary>
    /// 读取 Linux 挂载信息
    /// </summary>
    /// <returns>挂载信息，读取失败时为空</returns>
    private static IReadOnlyDictionary<string, FurionSandboxHostLinuxMount>? TryReadLinuxMounts()
    {
        try
        {
            return FurionSandboxHostSystemParsers.ParseLinuxMountInfo(File.ReadAllText("/proc/self/mountinfo"));
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }

    /// <summary>
    /// 解析磁盘卷去重键
    /// </summary>
    /// <param name="drive">磁盘卷</param>
    /// <param name="linuxMounts">Linux 挂载信息，非 Linux 时为空</param>
    /// <returns>去重键，需要跳过时为空</returns>
    private static string? ResolveDiskKey(DriveInfo drive, IReadOnlyDictionary<string, FurionSandboxHostLinuxMount>? linuxMounts)
    {
        var mountPoint = drive.RootDirectory.FullName;
        if (linuxMounts is null)
        {
            return mountPoint;
        }

        if (linuxMounts.TryGetValue(mountPoint, out var mount))
        {
            if (mountPoint != "/"
                && (mount.Source.Length == 0
                    || mount.Source == "none"
                    || IsLinuxPseudoFileSystem(mount.FileSystem)))
            {
                return null;
            }

            return mount.Source.Length > 0 ? mount.Source : mountPoint;
        }

        return drive.DriveType is DriveType.Fixed or DriveType.Removable ? mountPoint : null;
    }

    /// <summary>
    /// 判断 Linux 文件系统是否为虚拟挂载
    /// </summary>
    /// <param name="fileSystem">文件系统类型</param>
    /// <returns>虚拟挂载返回真</returns>
    private static bool IsLinuxPseudoFileSystem(string fileSystem)
    {
        return fileSystem is "overlay"
            or "tmpfs"
            or "devtmpfs"
            or "proc"
            or "sysfs"
            or "devpts"
            or "cgroup"
            or "cgroup2"
            or "pstore"
            or "bpf"
            or "tracefs"
            or "debugfs"
            or "securityfs"
            or "configfs"
            or "fusectl"
            or "hugetlbfs"
            or "mqueue"
            or "binfmt_misc"
            or "autofs"
            or "efivarfs"
            or "ramfs"
            or "nsfs"
            or "rpc_pipefs"
            or "9p"
            or "virtiofs";
    }

    /// <summary>
    /// 读取 Windows 系统磁盘累计字节数
    /// </summary>
    /// <returns>系统磁盘 IO 累计读数，读取失败时为空</returns>
    private static FurionSandboxHostSystemDiskIoReading? ReadWindowsSystemDiskIo()
    {
        var query = IntPtr.Zero;
        try
        {
            if (FurionSandboxHostNativeMethods.PdhOpenQuery(null, IntPtr.Zero, out query) != 0)
            {
                return null;
            }

            if (FurionSandboxHostNativeMethods.PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", IntPtr.Zero, out var readCounter) != 0
                || FurionSandboxHostNativeMethods.PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", IntPtr.Zero, out var writeCounter) != 0)
            {
                return null;
            }

            if (FurionSandboxHostNativeMethods.PdhCollectQueryData(query) != 0)
            {
                return null;
            }

            if (FurionSandboxHostNativeMethods.PdhGetRawCounterValue(readCounter, out _, out var readRaw) != 0
                || FurionSandboxHostNativeMethods.PdhGetRawCounterValue(writeCounter, out _, out var writeRaw) != 0)
            {
                return null;
            }

            if (readRaw.CStatus != 0 || writeRaw.CStatus != 0)
            {
                return null;
            }

            return new FurionSandboxHostSystemDiskIoReading(Math.Max(0, readRaw.FirstValue), Math.Max(0, writeRaw.FirstValue));
        }
        finally
        {
            if (query != IntPtr.Zero)
            {
                _ = FurionSandboxHostNativeMethods.PdhCloseQuery(query);
            }
        }
    }

    /// <summary>
    /// 读取 Windows CPU 累计时间
    /// </summary>
    /// <returns>CPU 累计时间片，调用失败时为空</returns>
    private static FurionSandboxHostCpuTimes? ReadWindowsCpuTimes()
    {
        if (!FurionSandboxHostNativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return null;
        }

        var total = (long)(ToTicks(kernel) + ToTicks(user));
        return total > 0 ? new FurionSandboxHostCpuTimes(total, (long)ToTicks(idle)) : null;
    }

    /// <summary>
    /// 把 Windows 文件时间转为 100 纳秒计数
    /// </summary>
    /// <param name="time">文件时间</param>
    /// <returns>100 纳秒计数</returns>
    private static ulong ToTicks(FurionSandboxHostFileTime time) => ((ulong)time.HighDateTime << 32) | time.LowDateTime;

    /// <summary>
    /// 读取 Windows 物理内存
    /// </summary>
    /// <returns>物理内存读数，调用失败时为空</returns>
    private static FurionSandboxHostMemoryReading? ReadWindowsMemory()
    {
        var status = new FurionSandboxHostMemoryStatusEx
        {
            Length = (uint)Marshal.SizeOf<FurionSandboxHostMemoryStatusEx>()
        };
        if (!FurionSandboxHostNativeMethods.GlobalMemoryStatusEx(ref status) || status.TotalPhysicalBytes == 0)
        {
            return null;
        }

        var total = (long)Math.Min(status.TotalPhysicalBytes, long.MaxValue);
        var available = status.AvailablePhysicalBytes > status.TotalPhysicalBytes
            ? total
            : (long)Math.Min(status.AvailablePhysicalBytes, long.MaxValue);
        return new FurionSandboxHostMemoryReading(total, Math.Clamp(available, 0, total));
    }

    /// <summary>
    /// 读取 Windows 物理内核数
    /// </summary>
    /// <returns>物理内核数，调用失败时为空</returns>
    private static int? ReadWindowsPhysicalCoreCount()
    {
        uint returnedLength = 0;
        _ = FurionSandboxHostNativeMethods.GetLogicalProcessorInformationEx(FurionSandboxHostNativeMethods.RelationProcessorCore, IntPtr.Zero, ref returnedLength);
        if (returnedLength == 0)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal((int)returnedLength);
        try
        {
            if (!FurionSandboxHostNativeMethods.GetLogicalProcessorInformationEx(FurionSandboxHostNativeMethods.RelationProcessorCore, buffer, ref returnedLength))
            {
                return null;
            }

            var cores = 0;
            var offset = 0;
            while (offset + 8 <= returnedLength)
            {
                var relationship = Marshal.ReadInt32(buffer, offset);
                var size = Marshal.ReadInt32(buffer, offset + 4);
                if (size <= 0 || offset + size > returnedLength)
                {
                    break;
                }

                if (relationship == FurionSandboxHostNativeMethods.RelationProcessorCore)
                {
                    cores++;
                }

                offset += size;
            }

            return cores > 0 ? cores : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 从 Linux sysfs 统计物理内核
    /// </summary>
    /// <returns>物理内核数，缺少拓扑信息时为空</returns>
    private static int? ReadLinuxSysfsPhysicalCoreCount()
    {
        var pairs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var directory in Directory.EnumerateDirectories("/sys/devices/system/cpu", "cpu*"))
        {
            var name = Path.GetFileName(directory);
            if (name.Length <= 3 || !int.TryParse(name.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            try
            {
                var package = File.ReadAllText(Path.Combine(directory, "topology", "physical_package_id")).Trim();
                var core = File.ReadAllText(Path.Combine(directory, "topology", "core_id")).Trim();
                if (package.Length > 0 && core.Length > 0)
                {
                    pairs.Add(package + ":" + core);
                }
            }
            catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
            {
                _ = exception;
            }
        }

        return pairs.Count > 0 ? pairs.Count : null;
    }

    /// <summary>
    /// 读取 macOS CPU 负载时间片
    /// </summary>
    /// <returns>CPU 累计时间片，调用失败时为空</returns>
    private static FurionSandboxHostCpuTimes? ReadMacCpuTimes()
    {
        uint count = 4;
        var result = FurionSandboxHostNativeMethods.host_statistics(
            s_macHostPort.Value,
            FurionSandboxHostNativeMethods.HostCpuLoadInfo,
            out var info,
            ref count);
        if (result != 0)
        {
            return null;
        }

        return FurionSandboxHostSystemParsers.ParseMacCpuTicks(info.UserTicks, info.SystemTicks, info.IdleTicks, info.NiceTicks);
    }

    /// <summary>
    /// 读取 macOS 物理内存
    /// </summary>
    /// <remarks>
    /// 可用量取 vm_statistics64 的 free inactive purgeable speculative 页数。
    /// </remarks>
    /// <returns>物理内存读数，调用失败时为空</returns>
    private static FurionSandboxHostMemoryReading? ReadMacMemory()
    {
        var total = ReadMacInt64("hw.memsize");
        var pageSize = ReadMacInt32("hw.pagesize");
        if (total is not > 0 || pageSize is not > 0)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal(MacVmStatisticsBufferBytes);
        try
        {
            for (var index = 0; index < MacVmStatisticsBufferBytes; index++)
            {
                Marshal.WriteByte(buffer, index, 0);
            }

            uint count = MacVmStatisticsBufferBytes / sizeof(uint);
            var result = FurionSandboxHostNativeMethods.host_statistics64(
                s_macHostPort.Value,
                FurionSandboxHostNativeMethods.HostVmInfo64,
                buffer,
                ref count);
            if (result != 0)
            {
                return null;
            }

            var free = (long)Marshal.ReadInt32(buffer, 0);
            var inactive = (long)Marshal.ReadInt32(buffer, 8);
            var purgeable = (long)Marshal.ReadInt32(buffer, 88);
            var speculative = (long)Marshal.ReadInt32(buffer, 92);
            var availablePages = Math.Max(0, free) + Math.Max(0, inactive) + Math.Max(0, purgeable) + Math.Max(0, speculative);
            var available = Math.Min(total.Value, availablePages * pageSize.Value);
            return new FurionSandboxHostMemoryReading(total.Value, available);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 读取 macOS 系统运行时长
    /// </summary>
    /// <returns>系统已运行秒数，调用失败时为空</returns>
    private static double? ReadMacSystemUptimeSeconds()
    {
        var buffer = Marshal.AllocHGlobal(16);
        try
        {
            nuint length = 16;
            if (FurionSandboxHostNativeMethods.sysctlbyname("kern.boottime", buffer, ref length, IntPtr.Zero, 0) != 0
                || length < sizeof(long))
            {
                return null;
            }

            var bootSeconds = Marshal.ReadInt64(buffer);
            if (bootSeconds <= 0)
            {
                return null;
            }

            var uptime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - bootSeconds;
            return Math.Max(0, uptime);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 读取 macOS sysctl 字符串
    /// </summary>
    /// <param name="name">sysctl 名称</param>
    /// <returns>字符串结果，读取失败时为空</returns>
    private static string? ReadMacString(string name)
    {
        nuint length = 0;
        if (FurionSandboxHostNativeMethods.sysctlbyname(name, IntPtr.Zero, ref length, IntPtr.Zero, 0) != 0
            || length == 0
            || length > 4096)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (FurionSandboxHostNativeMethods.sysctlbyname(name, buffer, ref length, IntPtr.Zero, 0) != 0)
            {
                return null;
            }

            var value = Marshal.PtrToStringUTF8(buffer, (int)length)?.TrimEnd('\0').Trim();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 读取 macOS sysctl 的 64 位整数
    /// </summary>
    /// <param name="name">sysctl 名称</param>
    /// <returns>整数结果，读取失败时为空</returns>
    private static long? ReadMacInt64(string name)
    {
        var buffer = Marshal.AllocHGlobal(sizeof(long));
        try
        {
            nuint length = sizeof(long);
            if (FurionSandboxHostNativeMethods.sysctlbyname(name, buffer, ref length, IntPtr.Zero, 0) != 0 || length < sizeof(long))
            {
                return null;
            }

            return Marshal.ReadInt64(buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 读取 macOS sysctl 的 32 位整数
    /// </summary>
    /// <param name="name">sysctl 名称</param>
    /// <returns>整数结果，读取失败时为空</returns>
    private static int? ReadMacInt32(string name)
    {
        var buffer = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            nuint length = sizeof(int);
            if (FurionSandboxHostNativeMethods.sysctlbyname(name, buffer, ref length, IntPtr.Zero, 0) != 0 || length < sizeof(int))
            {
                return null;
            }

            return Marshal.ReadInt32(buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 读取单个磁盘卷
    /// </summary>
    /// <param name="drive">磁盘卷</param>
    /// <returns>磁盘卷读数，跳过时为空</returns>
    private static FurionSandboxHostDiskReading? TryReadDrive(DriveInfo drive)
    {
        try
        {
            var driveType = drive.DriveType;
            if (driveType is DriveType.NoRootDirectory or DriveType.CDRom or DriveType.Network or DriveType.Ram)
            {
                return null;
            }

            if (!drive.IsReady)
            {
                return null;
            }

            var total = drive.TotalSize;
            if (total <= 0)
            {
                return null;
            }

            var fileSystem = string.Empty;
            try
            {
                fileSystem = drive.DriveFormat;
            }
            catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
            {
                _ = exception;
            }

            var available = Math.Clamp(drive.AvailableFreeSpace, 0, total);
            return new FurionSandboxHostDiskReading(
                drive.Name,
                drive.RootDirectory.FullName,
                fileSystem,
                driveType.ToString(),
                total,
                available);
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return null;
        }
    }
}
