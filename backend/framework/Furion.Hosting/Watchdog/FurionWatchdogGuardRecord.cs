// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 执行中的看门狗守卫记录
/// </summary>
/// <remarks>
/// 看门狗给一次调用设上限，超时后中止。
/// 一条记录对应一次正在执行、尚未结束的调用。
/// </remarks>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Phase">阶段名，说明这次调用发生在哪个生命周期阶段</param>
/// <param name="Scope">归因范围，说明这次调用做了什么</param>
/// <param name="StartedAtUtc">开始时间，UTC 时间</param>
/// <param name="DeadlineUtc">截止时间，UTC 时间，超过即判定超时</param>
public sealed record FurionWatchdogGuardRecord(
    string PluginId,
    string Phase,
    string Scope,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset DeadlineUtc);
