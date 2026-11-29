// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 热安装演示健康检查
/// </summary>
/// <remarks>
/// 插件激活时被自动扫描登记，检查结果固定为健康。
/// </remarks>
public sealed class HotHealthCheck : IHealthCheck
{
    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(HealthCheckResult.Healthy("hot"));
}
