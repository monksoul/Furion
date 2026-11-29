// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心事件可观测标记的测试
/// </summary>
public sealed class FurionPluginLifecycleEventObservabilityTests
{
    /// <summary>
    /// 插件注册中心的全部事件都实现可观测标记
    /// </summary>
    [Test]
    public async Task PluginRegistryEvents_AllImplementObservableMarker()
    {
        var eventTypes = typeof(FurionPluginReloadedEvent).Assembly.GetTypes()
            .Where(static type => type.Namespace == "Furion.Plugins.Registry.Events"
                && type.IsClass
                && !type.IsAbstract)
            .ToArray();

        await Assert.That(eventTypes).IsNotEmpty();
        foreach (var eventType in eventTypes)
        {
            await Assert.That(typeof(IFurionObservableEvent).IsAssignableFrom(eventType)).IsTrue().Because($"Plugin registry event {eventType.FullName} must implement {nameof(IFurionObservableEvent)}.");
        }
    }

    /// <summary>
    /// 看门狗类事件实现可观测标记
    /// </summary>
    [Test]
    public async Task WatchdogEvents_ImplementObservableMarker()
    {
        var eventTypes = typeof(FurionWatchdogTimeoutEvent).Assembly.GetTypes()
            .Where(static type => type.Namespace == "Furion.Watchdog"
                && type.IsClass
                && !type.IsAbstract
                && type.Name.EndsWith("Event", StringComparison.Ordinal))
            .ToArray();

        await Assert.That(eventTypes).IsNotEmpty();
        foreach (var eventType in eventTypes)
        {
            await Assert.That(typeof(IFurionObservableEvent).IsAssignableFrom(eventType)).IsTrue().Because($"Watchdog event {eventType.FullName} must implement {nameof(IFurionObservableEvent)}.");
        }
    }
}
