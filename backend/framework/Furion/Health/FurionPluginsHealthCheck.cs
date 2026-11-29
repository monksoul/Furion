// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Health;

/// <summary>
/// 把全部运行插件聚合成一个结果的健康检查
/// </summary>
/// <remarks>
/// 插件安装或卸载后不用重新注册本检查。
/// 聚合结果取已评估插件的最差状态，跳过求值的检查项不参与聚合。
/// </remarks>
/// <param name="executor">健康检查执行器</param>
internal sealed class FurionPluginsHealthCheck(FurionPluginHealthCheckExecutor executor) : IHealthCheck
{
    /// <summary>
    /// 聚合检查注册名
    /// </summary>
    public const string RegistrationName = "furion-plugins";

    /// <summary>
    /// 聚合检查标签
    /// </summary>
    public const string Tag = "furion-plugin";

    /// <summary>
    /// 检查项被跳过时写入结果数据的键
    /// </summary>
    internal const string SkippedDataKey = "skipped";

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var reports = await executor.EvaluateAllAsync(cancellationToken).ConfigureAwait(false);
        var statuses = new List<HealthStatus>(reports.Count);
        foreach (var report in reports)
        {
            var evaluated = report.Report.Entries.Values
                .Where(static entry => !IsSkipped(entry))
                .Select(static entry => entry.Status)
                .ToArray();
            if (evaluated.Length > 0)
            {
                statuses.Add(evaluated.Min());
            }
        }

        return statuses.Count == 0
            ? HealthCheckResult.Healthy("No plugin health check was evaluated in this round.")
            : Aggregate(statuses);
    }

    /// <summary>
    /// 判断检查项是否被跳过
    /// </summary>
    /// <param name="entry">健康报告条目</param>
    /// <returns>条目被跳过时返回真</returns>
    private static bool IsSkipped(HealthReportEntry entry)
        => entry.Data is not null
            && entry.Data.TryGetValue(SkippedDataKey, out var skipped)
            && skipped is true;

    /// <summary>
    /// 把插件健康状态聚合成一个结果
    /// </summary>
    /// <param name="statuses">各插件健康状态</param>
    /// <returns>聚合结果，取各插件最差状态</returns>
    internal static HealthCheckResult Aggregate(IReadOnlyList<HealthStatus> statuses)
    {
        if (statuses.Count == 0)
        {
            return HealthCheckResult.Healthy("No active plugins.");
        }

        var healthy = 0;
        var degraded = 0;
        var unhealthy = 0;
        foreach (var status in statuses)
        {
            switch (status)
            {
                case HealthStatus.Healthy:
                    healthy++;
                    break;
                case HealthStatus.Degraded:
                    degraded++;
                    break;
                default:
                    unhealthy++;
                    break;
            }
        }

        var worst = statuses.Min();

        var description =
            $"{healthy} healthy, {degraded} degraded, {unhealthy} unhealthy across {statuses.Count} plugins.";
        var data = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["healthy"] = healthy,
            ["degraded"] = degraded,
            ["unhealthy"] = unhealthy,
            ["total"] = statuses.Count,
        };

        return new HealthCheckResult(worst, description, data: data);
    }
}
