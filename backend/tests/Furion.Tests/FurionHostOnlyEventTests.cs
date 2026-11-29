// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 系统事件发布权限的测试集合
/// </summary>
/// <remarks>
/// 插件状态事件只允许大脑发布。
/// 插件侧不得发布插件状态事件。
/// </remarks>
public sealed class FurionHostOnlyEventTests
{
    /// <summary>
    /// 验证插件视图无法发布插件状态事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OwnedBus_PublishingLifecycleEvent_Throws(CancellationToken cancellationToken)
    {
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var owned = new FurionOwnedEventBus(inner, "acme");

        var exception = (await Assert.That(() => owned.PublishAsync(new FurionPluginUninstalledEvent("victim", "1.0.0", removeData: true, assemblyName: null), cancellationToken)).ThrowsExactly<FurionEventException>())!;

        await Assert.That(exception.Code).IsEqualTo("event.host_only_publisher");
        await Assert.That(exception.Message).Contains("FurionPluginUninstalledEvent");
        await Assert.That(exception.Message).Contains("acme");
    }

    /// <summary>
    /// 验证大脑发布同一事件照常投递
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Brain_PublishingLifecycleEvent_Delivers(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var received = 0;
        bus.Subscribe<FurionPluginDisabledEvent>((_, _) =>
        {
            received++;
            return Task.CompletedTask;
        }, FurionDefaults.BrainId);

        await bus.PublishAsync(new FurionPluginDisabledEvent("demo"), cancellationToken);

        await Assert.That(received).IsEqualTo(1);
    }

    /// <summary>
    /// 验证插件自有事件不受限制
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OwnedBus_PublishingCustomEvent_Delivers(CancellationToken cancellationToken)
    {
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var owned = new FurionOwnedEventBus(inner, "acme");
        var received = 0;
        owned.Subscribe<string>((_, _) =>
        {
            received++;
            return Task.CompletedTask;
        });

        await owned.PublishAsync("hello", cancellationToken);

        await Assert.That(received).IsEqualTo(1);
    }
}
