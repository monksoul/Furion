// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 宿主健康检查项行
/// </summary>
/// <param name="Name">检查项名称</param>
/// <param name="Status">健康状态小写标识</param>
/// <param name="DurationMs">检查耗时毫秒</param>
/// <param name="Description">状态描述，无描述时为空</param>
public sealed record FurionSandboxHostHealthCheckRow(string Name, string Status, double DurationMs, string? Description);

/// <summary>
/// 宿主健康行
/// </summary>
/// <param name="InstanceId">宿主实例标识，进程重启后变化</param>
/// <param name="StartedAtUtc">宿主进程启动时间，UTC 时间</param>
/// <param name="Status">聚合健康状态小写标识</param>
/// <param name="TotalDurationMs">本次健康检查总耗时毫秒</param>
/// <param name="Checks">宿主注册的检查项行</param>
public sealed record FurionSandboxHostHealthRow(string InstanceId, DateTimeOffset StartedAtUtc, string Status, double TotalDurationMs, IReadOnlyList<FurionSandboxHostHealthCheckRow> Checks);

/// <summary>
/// 插件健康检查项行
/// </summary>
/// <param name="Name">检查项名称</param>
/// <param name="Status">健康状态小写标识</param>
/// <param name="Description">状态描述，无描述时为空</param>
/// <param name="DurationMs">检查耗时毫秒</param>
/// <param name="Kernel">是否大脑内置检查项，为假表示来自插件自检</param>
public sealed record FurionSandboxPluginHealthCheckRow(string Name, string Status, string? Description, double DurationMs, bool Kernel)
{
    /// <summary>
    /// 本轮是否跳过求值，默认假
    /// </summary>
    public bool Skipped { get; init; }
}

/// <summary>
/// 插件健康行
/// </summary>
/// <remarks>
/// 每次查询都重新检查，不是缓存的旧结果。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Status">聚合健康状态小写标识</param>
/// <param name="CheckedAtUtc">报告生成时刻</param>
/// <param name="Checks">插件检查项行</param>
public sealed record FurionSandboxPluginHealthRow(string PluginId, string Status, DateTimeOffset CheckedAtUtc, IReadOnlyList<FurionSandboxPluginHealthCheckRow> Checks);

/// <summary>
/// 插件健康列表响应
/// </summary>
/// <remarks>
/// 返回全部运行中插件的健康行，不分页。
/// </remarks>
/// <param name="Items">运行面插件健康行数组</param>
public sealed record FurionSandboxPluginHealthListRow(IReadOnlyList<FurionSandboxPluginHealthRow> Items);
