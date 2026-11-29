// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 观测存储查询契约的测试
/// </summary>
/// <remarks>
/// 插件过滤条件只放在查询对象里。
/// </remarks>
public sealed class FurionStoreContractTests
{
    /// <summary>
    /// 验证发现记录与看门狗超时查询只有一处插件过滤入口
    /// </summary>
    [Test]
    public async Task ObservationQueries_HaveSinglePluginFilterPath()
    {
        var discoveryQuery = typeof(IFurionDiscoveryStore).GetMethod(nameof(IFurionDiscoveryStore.QueryAsync))!;
        var watchdogQuery = typeof(IFurionWatchdogMonitorStore).GetMethod(nameof(IFurionWatchdogMonitorStore.QueryTimeouts))!;

        await Assert.That(discoveryQuery.GetParameters().Any(parameter => parameter.Name == "pluginId")).IsFalse()
            .Because("the discovery query must take the plugin filter only from FurionDiscoveryQuery.PluginId");
        await Assert.That(watchdogQuery.GetParameters().Any(parameter => parameter.Name == "pluginId")).IsFalse()
            .Because("the watchdog query must take the plugin filter only from FurionWatchdogTimeoutQuery.PluginId");

        await Assert.That(typeof(FurionDiscoveryQuery).GetProperty(nameof(FurionDiscoveryQuery.PluginId))).IsNotNull();
        await Assert.That(typeof(FurionWatchdogTimeoutQuery).GetProperty(nameof(FurionWatchdogTimeoutQuery.PluginId))).IsNotNull();
    }
}
