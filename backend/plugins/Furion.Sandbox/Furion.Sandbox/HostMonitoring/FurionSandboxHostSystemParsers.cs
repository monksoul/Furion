// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;
using System.Text;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主平台文本解析器
/// </summary>
/// <remarks>
/// 输入均为平台原始文本，解析失败返回空。
/// 所有方法不访问文件系统与系统调用。
/// </remarks>
internal static class FurionSandboxHostSystemParsers
{
    /// <summary>
    /// 解析 Linux 的 CPU 汇总行
    /// </summary>
    /// <param name="content">/proc/stat 文件文本</param>
    /// <returns>CPU 累计时间片，解析失败时为空</returns>
    internal static FurionSandboxHostCpuTimes? ParseProcStat(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        var line = content.Split('\n', 2)[0].Trim();
        var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 5 || !string.Equals(fields[0], "cpu", StringComparison.Ordinal))
        {
            return null;
        }

        long total = 0;
        long idle = 0;
        var lastIndex = Math.Min(fields.Length - 1, 8);
        for (var index = 1; index <= lastIndex; index++)
        {
            if (!long.TryParse(fields[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0)
            {
                return null;
            }

            total += value;
            if (index == 4)
            {
                idle += value;
            }
            else if (index == 5)
            {
                idle += value;
            }
        }

        return total > 0 ? new FurionSandboxHostCpuTimes(total, idle) : null;
    }

    /// <summary>
    /// 解析 Linux 的物理内存信息
    /// </summary>
    /// <param name="content">/proc/meminfo 文件文本</param>
    /// <returns>物理内存读数，解析失败时为空</returns>
    internal static FurionSandboxHostMemoryReading? ParseProcMemInfo(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        long? totalKb = null;
        long? availableKb = null;
        long freeKb = 0;
        long buffersKb = 0;
        long cachedKb = 0;
        foreach (var rawLine in content.Split('\n'))
        {
            var colon = rawLine.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var key = rawLine[..colon].Trim();
            var valueFields = rawLine[(colon + 1)..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (valueFields.Length == 0 || !long.TryParse(valueFields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0)
            {
                continue;
            }

            switch (key)
            {
                case "MemTotal":
                    totalKb = value;
                    break;
                case "MemAvailable":
                    availableKb = value;
                    break;
                case "MemFree":
                    freeKb = value;
                    break;
                case "Buffers":
                    buffersKb = value;
                    break;
                case "Cached":
                    cachedKb = value;
                    break;
            }
        }

        if (totalKb is not > 0)
        {
            return null;
        }

        var available = availableKb ?? ((freeKb + buffersKb + cachedKb) > 0 ? freeKb + buffersKb + cachedKb : 0);
        var totalBytes = totalKb.Value * 1024;
        var availableBytes = Math.Min(available * 1024, totalBytes);
        return new FurionSandboxHostMemoryReading(totalBytes, Math.Max(0, availableBytes));
    }

    /// <summary>
    /// 从 /proc/cpuinfo 统计物理内核
    /// </summary>
    /// <param name="content">/proc/cpuinfo 文件文本</param>
    /// <returns>物理内核数，缺少拓扑字段时为空</returns>
    internal static int? ParseProcCpuInfoPhysicalCores(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var pairs = new HashSet<string>(StringComparer.Ordinal);
        string? physicalId = null;
        string? coreId = null;
        var incomplete = false;

        void Flush()
        {
            if (physicalId is null && coreId is null)
            {
                return;
            }

            if (physicalId is null || coreId is null)
            {
                incomplete = true;
                return;
            }

            pairs.Add(physicalId + ":" + coreId);
        }

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                Flush();
                physicalId = null;
                coreId = null;
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (string.Equals(key, "physical id", StringComparison.Ordinal))
            {
                physicalId = value;
            }
            else if (string.Equals(key, "core id", StringComparison.Ordinal))
            {
                coreId = value;
            }
        }

        Flush();
        return !incomplete && pairs.Count > 0 ? pairs.Count : null;
    }

    /// <summary>
    /// 解析 /etc/os-release 的操作系统名称
    /// </summary>
    /// <param name="content">os-release 文件文本</param>
    /// <returns>操作系统名称，缺失时为空</returns>
    internal static string? ParseOsRelease(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            const string prefix = "PRETTY_NAME=";
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var value = line[prefix.Length..].Trim();
            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            value = value.Replace("\\\"", "\"", StringComparison.Ordinal);
            return value.Length > 0 ? value : null;
        }

        return null;
    }

    /// <summary>
    /// 解析 /etc/timezone 的时区标识
    /// </summary>
    /// <param name="content">/etc/timezone 文件文本</param>
    /// <returns>时区标识，缺失时为空</returns>
    internal static string? ParseEtcTimezone(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            return line;
        }

        return null;
    }

    /// <summary>
    /// 从 zoneinfo 路径提取时区标识
    /// </summary>
    /// <param name="path">时区文件路径</param>
    /// <returns>时区标识，无法提取时为空</returns>
    internal static string? ExtractZoneIdFromPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var normalized = path.Replace('\\', '/');
        const string marker = "zoneinfo/";
        var index = normalized.LastIndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var id = normalized[(index + marker.Length)..].Trim('/');
        if (id.StartsWith("posix/", StringComparison.Ordinal))
        {
            id = id["posix/".Length..];
        }
        else if (id.StartsWith("right/", StringComparison.Ordinal))
        {
            id = id["right/".Length..];
        }

        return id.Length > 0 ? id : null;
    }

    /// <summary>
    /// 解析 Linux 系统运行时长
    /// </summary>
    /// <param name="content">/proc/uptime 文件文本</param>
    /// <returns>系统已运行秒数，无法解析时为空</returns>
    internal static double? ParseProcUptime(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var span = content.AsSpan().Trim();
        var end = 0;
        while (end < span.Length && !char.IsWhiteSpace(span[end]))
        {
            end++;
        }

        if (!double.TryParse(span[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            || !double.IsFinite(seconds)
            || seconds < 0)
        {
            return null;
        }

        return Math.Round(seconds, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 解析 Linux 挂载信息
    /// </summary>
    /// <param name="content">/proc/self/mountinfo 文件文本</param>
    /// <returns>挂载点到文件系统与挂载源的映射</returns>
    internal static IReadOnlyDictionary<string, FurionSandboxHostLinuxMount> ParseLinuxMountInfo(string content)
    {
        var mounts = new Dictionary<string, FurionSandboxHostLinuxMount>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(content))
        {
            return mounts;
        }

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var separator = line.IndexOf(" - ", StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            var left = line[..separator].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var right = line[(separator + 3)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (left.Length < 5 || right.Length < 2)
            {
                continue;
            }

            mounts[UnescapeMountInfoField(left[4])] = new FurionSandboxHostLinuxMount(
                right[0],
                UnescapeMountInfoField(right[1]));
        }

        return mounts;
    }

    /// <summary>
    /// 还原 mountinfo 字段中的八进制转义
    /// </summary>
    /// <param name="value">原始字段文本</param>
    /// <returns>还原后的字段文本</returns>
    private static string UnescapeMountInfoField(string value)
    {
        if (!value.Contains('\\'))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (current == '\\'
                && index + 3 < value.Length
                && value[index + 1] is >= '0' and <= '7'
                && value[index + 2] is >= '0' and <= '7'
                && value[index + 3] is >= '0' and <= '7')
            {
                var code = ((value[index + 1] - '0') << 6) | ((value[index + 2] - '0') << 3) | (value[index + 3] - '0');
                builder.Append((char)code);
                index += 3;
            }
            else
            {
                builder.Append(current);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// 解析 Linux 磁盘累计读写字节数
    /// </summary>
    /// <param name="content">/proc/diskstats 文件文本</param>
    /// <returns>系统磁盘 IO 累计读数，解析失败时为空</returns>
    internal static FurionSandboxHostSystemDiskIoReading? ParseLinuxDiskStats(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        var candidates = new List<(string Name, long ReadSectors, long WriteSectors)>();
        foreach (var line in content.Split('\n'))
        {
            var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 10 || !IsPhysicalDiskName(fields[2]))
            {
                continue;
            }

            if (!long.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out var readSectors)
                || !long.TryParse(fields[9], NumberStyles.None, CultureInfo.InvariantCulture, out var writeSectors))
            {
                continue;
            }

            candidates.Add((fields[2], readSectors, writeSectors));
        }

        long readBytes = 0;
        long writeBytes = 0;
        var found = false;
        foreach (var candidate in candidates)
        {
            var isPartition = false;
            foreach (var other in candidates)
            {
                if (IsPartitionName(candidate.Name, other.Name))
                {
                    isPartition = true;
                    break;
                }
            }

            if (isPartition)
            {
                continue;
            }

            readBytes += candidate.ReadSectors * 512;
            writeBytes += candidate.WriteSectors * 512;
            found = true;
        }

        return found ? new FurionSandboxHostSystemDiskIoReading(readBytes, writeBytes) : null;
    }

    /// <summary>
    /// 判断是否为分区设备名
    /// </summary>
    /// <param name="name">候选设备名</param>
    /// <param name="parent">父设备名</param>
    /// <returns>分区返回真</returns>
    private static bool IsPartitionName(string name, string parent)
    {
        if (parent.Length >= name.Length || !name.StartsWith(parent, StringComparison.Ordinal))
        {
            return false;
        }

        var suffix = name.AsSpan(parent.Length);
        if (suffix[0] == 'p' && suffix.Length > 1)
        {
            suffix = suffix[1..];
        }

        foreach (var character in suffix)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return suffix.Length > 0;
    }

    /// <summary>
    /// 判断是否为物理磁盘设备名
    /// </summary>
    /// <param name="name">设备名</param>
    /// <returns>物理磁盘返回真</returns>
    private static bool IsPhysicalDiskName(string name)
    {
        foreach (var prefix in s_virtualDiskPrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return name.Length > 0;
    }

    /// <summary>
    /// 虚拟磁盘设备名前缀
    /// </summary>
    private static readonly string[] s_virtualDiskPrefixes =
    [
        "loop", "ram", "dm-", "md", "zram", "sr", "fd"
    ];

    /// <summary>
    /// 生成 macOS CPU 时间片
    /// </summary>
    /// <param name="user">用户态时间片</param>
    /// <param name="system">内核态时间片</param>
    /// <param name="idle">空闲时间片</param>
    /// <param name="nice">低优先级用户态时间片</param>
    /// <returns>CPU 累计时间片</returns>
    internal static FurionSandboxHostCpuTimes ParseMacCpuTicks(uint user, uint system, uint idle, uint nice)
    {
        var total = (long)user + system + idle + nice;
        return new FurionSandboxHostCpuTimes(total, idle);
    }
}
