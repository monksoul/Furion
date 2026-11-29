// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 样板插件健康检查
/// </summary>
/// <remarks>
/// IHealthCheck 实现自动发现并登记，卸载时自动摘除。
/// </remarks>
public sealed class DemoHealthCheck : IHealthCheck
{
    /// <summary>
    /// 返回插件实时健康状态并附带运行计数
    /// </summary>
    /// <param name="context">健康检查上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>健康检查结果</returns>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var data = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["heartbeats"] = DemoState.Heartbeats,
            ["pings"] = DemoState.Pings
        };

        return Task.FromResult(HealthCheckResult.Healthy("Demo plugin is running.", data));
    }
}
