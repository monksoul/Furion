// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件运行时释放路径测试
/// </summary>
/// <remarks>
/// 禁用与卸载共用同一条释放路径。
/// 释放路径把这两个事件接到同一个回调。
/// </remarks>
public sealed class FurionPluginReleasePathTests
{
    /// <summary>
    /// 验证空事件总线与空释放动作抛出参数空异常
    /// </summary>
    [Test]
    public async Task Subscribe_NullArguments_ThrowsArgumentNullException()
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var exception = (await Assert.That(() => FurionPluginReleasePath.Subscribe(null!, (_, _) => Task.CompletedTask)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("eventBus");
        var exception2 = (await Assert.That(() => FurionPluginReleasePath.Subscribe(bus, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("release");
    }

    /// <summary>
    /// 验证禁用与卸载事件调用同一条释放路径
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Subscribe_BothEvents_InvokeSameRelease(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var released = new List<string>();
        FurionPluginReleasePath.Subscribe(bus, (pluginId, _) =>
        {
            lock (released)
            {
                released.Add(pluginId);
            }

            return Task.CompletedTask;
        });

        await Assert.That(bus.SubscriptionCount(typeof(FurionPluginDisabledEvent))).IsEqualTo(1);
        await Assert.That(bus.SubscriptionCount(typeof(FurionPluginUninstalledEvent))).IsEqualTo(1);

        await bus.PublishAsync(new FurionPluginDisabledEvent("demo"), cancellationToken);
        await bus.PublishAsync(new FurionPluginUninstalledEvent("demo", "1.0.0", false, null), cancellationToken);

        await Assert.That(released).IsEquivalentTo(["demo", "demo"], CollectionOrdering.Matching);
    }
}
