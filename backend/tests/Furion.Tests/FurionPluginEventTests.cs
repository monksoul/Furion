// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;
using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心事件归因测试
/// </summary>
/// <remarks>
/// 默认把来源插件标识作为定向归因目标。
/// 跨插件事件可覆写定向目标，不改变来源插件标识。
/// </remarks>
public sealed class FurionPluginEventTests
{
    /// <summary>
    /// 验证默认定向目标等于来源插件
    /// </summary>
    [Test]
    public async Task TargetPluginId_DefaultsToSourcePlugin()
    {
        var pluginEvent = new TestEvent("source");

        await Assert.That(pluginEvent.PluginId).IsEqualTo("source");
        await Assert.That(pluginEvent.TargetPluginId).IsEqualTo("source");
    }

    /// <summary>
    /// 验证派生事件可覆写定向目标
    /// </summary>
    [Test]
    public async Task TargetPluginId_DerivedEvent_CanTargetAnotherPlugin()
    {
        var pluginEvent = new TestEvent("source") { Target = "target" };

        await Assert.That(pluginEvent.PluginId).IsEqualTo("source");
        await Assert.That(pluginEvent.TargetPluginId).IsEqualTo("target");
    }

    /// <summary>
    /// 验证生命周期事件的属性读法与接口读法一致
    /// </summary>
    /// <remarks>
    /// 事件总线按接口读取归因，订阅方按属性读取，两者必须返回同一个值。
    /// </remarks>
    [Test]
    public async Task LifecycleEvents_AttributeAndInterfaceReads_Match()
    {
        var activated = new FurionPluginActivatedEvent("demo") { ErrorCode = "plugin.demo" };
        var deactivated = new FurionPluginDeactivatedEvent("demo") { ErrorCode = "plugin.demo" };

        await AssertAttribution(activated, "succeeded", "activate", "plugin.demo");
        await AssertAttribution(deactivated, "succeeded", "deactivate", "plugin.demo");
    }

    /// <summary>
    /// 校验一个事件的属性读法与接口读法
    /// </summary>
    /// <param name="pluginEvent">待校验事件</param>
    /// <param name="outcome">期望结局</param>
    /// <param name="stage">期望阶段</param>
    /// <param name="errorCode">期望错误码</param>
    private static async Task AssertAttribution(FurionPluginEvent pluginEvent, string outcome, string stage, string errorCode)
    {
        var attribution = (await Assert.That(pluginEvent).IsAssignableTo<IFurionEventAttribution>())!;
        await Assert.That(pluginEvent.Outcome).IsEqualTo(outcome);
        await Assert.That(attribution.Outcome).IsEqualTo(outcome);
        await Assert.That(pluginEvent.Stage).IsEqualTo(stage);
        await Assert.That(attribution.Stage).IsEqualTo(stage);
        await Assert.That(pluginEvent.ErrorCode).IsEqualTo(errorCode);
        await Assert.That(attribution.ErrorCode).IsEqualTo(errorCode);
        await Assert.That(attribution.TargetPluginId).IsEqualTo(pluginEvent.TargetPluginId);
    }

    /// <summary>
    /// 测试用插件事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    private sealed class TestEvent(string pluginId) : FurionPluginEvent(pluginId)
    {
        /// <summary>
        /// 覆写的定向目标
        /// </summary>
        public string? Target { get; init; }

        /// <inheritdoc />
        public override string? TargetPluginId => Target ?? base.TargetPluginId;
    }
}
