// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.HostMonitoring;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主平台文本解析器测试
/// </summary>
/// <remarks>
/// 使用固定样例验证 Linux 与 macOS 原始文本的解析边界。
/// </remarks>
public sealed class FurionSandboxHostSystemParsersTests
{
    /// <summary>
    /// 验证 /proc/stat 只取 CPU 汇总行并把 iowait 计入空闲
    /// </summary>
    [Test]
    public async Task ParseProcStat_AggregatesFieldsAndIdle()
    {
        const string content = "cpu  100 20 30 500 40 5 6 7 0 0\ncpu0 10 2 3 50 4 0 0 0 0 0\n";

        var times = FurionSandboxHostSystemParsers.ParseProcStat(content);

        await Assert.That(times).IsEqualTo(new FurionSandboxHostCpuTimes(708, 540));
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcStat("cpu0 1 2 3 4")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcStat("cpu 1 2 x 4")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcStat(string.Empty)).IsNull();
    }

    /// <summary>
    /// 验证 /proc/meminfo 以字节返回内存总量与可用量
    /// </summary>
    [Test]
    public async Task ParseProcMemInfo_ReadsTotalAndAvailable()
    {
        const string content = "MemTotal:       16384000 kB\nMemFree:         1000000 kB\nMemAvailable:    4096000 kB\nBuffers:          100000 kB\n";

        var memory = FurionSandboxHostSystemParsers.ParseProcMemInfo(content);

        await Assert.That(memory).IsNotNull();
        await Assert.That(memory!.Value.TotalBytes).IsEqualTo(16_384_000L * 1024);
        await Assert.That(memory.Value.AvailableBytes).IsEqualTo(4_096_000L * 1024);
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcMemInfo("MemTotal: bad kB")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcMemInfo("MemTotal: 0 kB")).IsNull();
    }

    /// <summary>
    /// 验证缺少 MemAvailable 时按空闲、缓冲与缓存相加估算
    /// </summary>
    [Test]
    public async Task ParseProcMemInfo_FallsBackToFreeBuffersAndCached()
    {
        const string content = "MemTotal: 1000 kB\nMemFree: 100 kB\nBuffers: 50 kB\nCached: 150 kB\n";

        var memory = FurionSandboxHostSystemParsers.ParseProcMemInfo(content);

        await Assert.That(memory).IsNotNull();
        await Assert.That(memory!.Value.TotalBytes).IsEqualTo(1000L * 1024);
        await Assert.That(memory.Value.AvailableBytes).IsEqualTo(300L * 1024);
    }

    /// <summary>
    /// 验证 /proc/uptime 读取首个秒数并过滤非法值
    /// </summary>
    [Test]
    public async Task ParseProcUptime_ReadsSeconds()
    {
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcUptime("277620.456 12345.00\n")).IsEqualTo(277620.46);
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcUptime("42.1 3.0")).IsEqualTo(42.1);
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcUptime(string.Empty)).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcUptime("abc 1.0")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcUptime("-1 0")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcUptime("NaN 0")).IsNull();
    }

    /// <summary>
    /// 验证 /proc/cpuinfo 按物理包号与内核号去重统计物理内核
    /// </summary>
    [Test]
    public async Task ParseProcCpuInfo_CountsDistinctPackageCorePairs()
    {
        var content = string.Join(
            "\n\n",
            new[]
            {
                "processor\t: 0\nphysical id\t: 0\ncore id\t\t: 0",
                "processor\t: 1\nphysical id\t: 0\ncore id\t\t: 1",
                "processor\t: 2\nphysical id\t: 0\ncore id\t\t: 0",
                "processor\t: 3\nphysical id\t: 0\ncore id\t\t: 1",
                "processor\t: 4\nphysical id\t: 1\ncore id\t\t: 0",
                "processor\t: 5\nphysical id\t: 1\ncore id\t\t: 1",
                "processor\t: 6\nphysical id\t: 1\ncore id\t\t: 0",
                "processor\t: 7\nphysical id\t: 1\ncore id\t\t: 1"
            });

        await Assert.That(FurionSandboxHostSystemParsers.ParseProcCpuInfoPhysicalCores(content)).IsEqualTo(4);
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcCpuInfoPhysicalCores("processor : 0\nprocessor : 1")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseProcCpuInfoPhysicalCores("processor : 0\nphysical id : 0\ncore id : 0\n\nprocessor : 1\nphysical id : 0")).IsNull();
    }

    /// <summary>
    /// 验证 /etc/os-release 读取带引号的系统显示名
    /// </summary>
    [Test]
    public async Task ParseOsRelease_ReadsPrettyName()
    {
        const string content = "NAME=\"Ubuntu\"\nPRETTY_NAME=\"Ubuntu 24.04.1 LTS\"\nID=ubuntu\n";

        await Assert.That(FurionSandboxHostSystemParsers.ParseOsRelease(content)).IsEqualTo("Ubuntu 24.04.1 LTS");
        await Assert.That(FurionSandboxHostSystemParsers.ParseOsRelease("NAME=Linux")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ParseOsRelease("PRETTY_NAME=\"\"")).IsNull();
    }

    /// <summary>
    /// 验证 Linux mountinfo 解析挂载源并还原转义字符
    /// </summary>
    [Test]
    public async Task ParseLinuxMountInfo_MapsMountPointToSource()
    {
        const string content =
            "85 69 8:48 / / rw,relatime - ext4 /dev/sdd rw\n"
            + "86 85 0:40 / /mnt/wslg rw,relatime - tmpfs none rw\n"
            + "87 86 8:48 / /mnt/wslg/distro ro,relatime - ext4 /dev/sdd rw\n"
            + "88 85 8:49 / /mnt/my\\040disk rw - ext4 /dev/sdc1 rw\n";

        var mounts = FurionSandboxHostSystemParsers.ParseLinuxMountInfo(content);

        await Assert.That(mounts.Count).IsEqualTo(4);
        await Assert.That(mounts["/"].FileSystem).IsEqualTo("ext4");
        await Assert.That(mounts["/"].Source).IsEqualTo("/dev/sdd");
        await Assert.That(mounts["/mnt/wslg"].Source).IsEqualTo("none");
        await Assert.That(mounts["/mnt/my disk"].Source).IsEqualTo("/dev/sdc1");
        await Assert.That(FurionSandboxHostSystemParsers.ParseLinuxMountInfo(string.Empty).Count).IsEqualTo(0);
        await Assert.That(FurionSandboxHostSystemParsers.ParseLinuxMountInfo("bad line\n").Count).IsEqualTo(0);
    }

    /// <summary>
    /// 验证时区文本与 zoneinfo 符号链接路径解析
    /// </summary>
    [Test]
    public async Task TimeZoneParsers_ExtractZoneId()
    {
        await Assert.That(FurionSandboxHostSystemParsers.ParseEtcTimezone("# comment\n\nAsia/Shanghai\n")).IsEqualTo("Asia/Shanghai");
        await Assert.That(FurionSandboxHostSystemParsers.ParseEtcTimezone("  # only\n\n")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ExtractZoneIdFromPath("/usr/share/zoneinfo/Asia/Shanghai")).IsEqualTo("Asia/Shanghai");
        await Assert.That(FurionSandboxHostSystemParsers.ExtractZoneIdFromPath("/var/db/timezone/zoneinfo/Asia/Shanghai")).IsEqualTo("Asia/Shanghai");
        await Assert.That(FurionSandboxHostSystemParsers.ExtractZoneIdFromPath("/usr/share/zoneinfo/posix/Europe/Berlin")).IsEqualTo("Europe/Berlin");
        await Assert.That(FurionSandboxHostSystemParsers.ExtractZoneIdFromPath("/etc/localtime")).IsNull();
        await Assert.That(FurionSandboxHostSystemParsers.ExtractZoneIdFromPath(string.Empty)).IsNull();
    }

    /// <summary>
    /// 验证 macOS CPU 时间片把四类状态合计为累计总量
    /// </summary>
    [Test]
    public async Task ParseMacCpuTicks_SumsAllStates()
    {
        var times = FurionSandboxHostSystemParsers.ParseMacCpuTicks(10, 20, 70, 5);

        await Assert.That(times.TotalTicks).IsEqualTo(105);
        await Assert.That(times.IdleTicks).IsEqualTo(70);
    }
}
