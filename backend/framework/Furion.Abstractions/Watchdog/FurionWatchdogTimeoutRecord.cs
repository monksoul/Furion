// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 看门狗超时记录
/// </summary>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Phase">阶段名</param>
/// <param name="Timeout">本次生效的限时</param>
/// <param name="Elapsed">实际耗时</param>
/// <param name="Disposition">超时处置方式</param>
/// <param name="ResourcesReleased">资源是否已回收</param>
/// <param name="TimestampUtc">记录时间，UTC</param>
public sealed record FurionWatchdogTimeoutRecord(
    string PluginId,
    string Phase,
    TimeSpan Timeout,
    TimeSpan Elapsed,
    FurionWatchdogDisposition Disposition,
    bool ResourcesReleased,
    DateTimeOffset TimestampUtc);
