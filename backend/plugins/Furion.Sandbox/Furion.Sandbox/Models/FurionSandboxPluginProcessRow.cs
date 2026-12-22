// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 进程型插件运行信息行
/// </summary>
/// <remarks>
/// 序列化后属性名为 camelCase。
/// CPU 使用率取两次读取之间的平均值，首次读取为空。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="ProcessId">进程 PID</param>
/// <param name="StartedAtUtc">进程启动时间</param>
/// <param name="UptimeSeconds">运行时长秒数</param>
/// <param name="CpuUsagePercent">CPU 使用率百分比</param>
/// <param name="WorkingSetBytes">内存占用字节数</param>
/// <param name="DiskReadBytesPerSecond">磁盘读取速率字节数，首次读取为空</param>
/// <param name="DiskWriteBytesPerSecond">磁盘写入速率字节数，首次读取为空</param>
public sealed record FurionSandboxPluginProcessRow(
    string PluginId,
    int ProcessId,
    DateTimeOffset StartedAtUtc,
    double UptimeSeconds,
    double? CpuUsagePercent,
    long WorkingSetBytes,
    double? DiskReadBytesPerSecond = null,
    double? DiskWriteBytesPerSecond = null);
