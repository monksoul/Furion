// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Health;

/// <summary>
/// 单个插件的健康报告
/// </summary>
public sealed class FurionPluginHealthReport
{
    /// <summary>
    /// 大脑内置检查项的标签
    /// </summary>
    /// <remarks>
    /// 内置检查不是插件注册的检查项。
    /// </remarks>
    public const string KernelTag = "kernel";

    /// <summary>
    /// 创建插件健康报告
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="checkedAtUtc">生成时刻，UTC</param>
    /// <param name="report">原生健康报告，含状态、检查项条目与总耗时</param>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentNullException">原生健康报告为空时抛出</exception>
    public FurionPluginHealthReport(string pluginId, DateTimeOffset checkedAtUtc, HealthReport report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(report);
        PluginId = pluginId;
        CheckedAtUtc = checkedAtUtc;
        Report = report;
    }

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 生成时刻，UTC
    /// </summary>
    public DateTimeOffset CheckedAtUtc { get; }

    /// <summary>
    /// 原生健康报告
    /// </summary>
    /// <remarks>
    /// 检查项名称就是条目键，大脑内置检查在条目 <see cref="HealthReportEntry.Tags"/> 里带 <see cref="KernelTag"/>。
    /// </remarks>
    public HealthReport Report { get; }
}
