// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 进程型插件的运行信息
/// </summary>
/// <remarks>
/// CPU 使用率取两次读取之间的平均值，首次读取为空。
/// 进程未运行或读取失败时查询面整体返回空。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="ProcessId">进程 PID</param>
/// <param name="StartedAtUtc">进程启动时间</param>
/// <param name="UptimeSeconds">运行时长秒数</param>
/// <param name="CpuUsagePercent">CPU 使用率百分比</param>
/// <param name="WorkingSetBytes">内存占用字节数</param>
/// <param name="DiskReadBytesPerSecond">磁盘读取速率字节数，首次读取为空</param>
/// <param name="DiskWriteBytesPerSecond">磁盘写入速率字节数，首次读取为空</param>
public sealed record FurionPluginProcessRuntime(
    string PluginId,
    int ProcessId,
    DateTimeOffset StartedAtUtc,
    double UptimeSeconds,
    double? CpuUsagePercent,
    long WorkingSetBytes,
    double? DiskReadBytesPerSecond,
    double? DiskWriteBytesPerSecond);
