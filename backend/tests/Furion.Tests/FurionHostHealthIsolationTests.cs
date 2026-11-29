// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Tests;

/// <summary>
/// 宿主健康与插件健康聚合口径测试
/// </summary>
/// <remarks>
/// 聚合结果取各插件的最差状态。
/// 任一插件不健康时聚合返回不健康，与插件健康检查规格一致。
/// </remarks>
public sealed class FurionHostHealthIsolationTests
{
    /// <summary>
    /// 验证不健康插件使聚合结果返回不健康
    /// </summary>
    [Test]
    public async Task UnhealthyPlugin_MakesAggregateUnhealthy()
    {
        var aggregate = FurionPluginsHealthCheck.Aggregate([HealthStatus.Healthy, HealthStatus.Unhealthy]);

        await Assert.That(aggregate.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(aggregate.Data["unhealthy"]).IsEqualTo(1);
        await Assert.That(aggregate.Data["healthy"]).IsEqualTo(1);
    }

    /// <summary>
    /// 验证全部插件健康时聚合结果保持健康
    /// </summary>
    [Test]
    public async Task HealthyPlugins_KeepHostHealthy()
    {
        var aggregate = FurionPluginsHealthCheck.Aggregate([HealthStatus.Healthy, HealthStatus.Healthy]);

        await Assert.That(aggregate.Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(aggregate.Data["total"]).IsEqualTo(2);
    }
}
