// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件装卸与启停事件负载测试
/// </summary>
/// <remarks>
/// 安装与卸载事件带标识与版本。
/// 启用与禁用事件带标识，失败事件带标识与错误信息。
/// </remarks>
public sealed class FurionPluginLifecycleEventsTests
{
    /// <summary>
    /// 验证安装与卸载事件负载
    /// </summary>
    [Test]
    public async Task InstalledAndUninstalledEvents_CarryIdAndVersion()
    {
        var installed = new FurionPluginInstalledEvent("demo", "1.0.0");
        var uninstalled = new FurionPluginUninstalledEvent("demo", "2.0.0", true, null);

        await Assert.That(installed.PluginId).IsEqualTo("demo");
        await Assert.That(installed.Version).IsEqualTo("1.0.0");
        await Assert.That(uninstalled.PluginId).IsEqualTo("demo");
        await Assert.That(uninstalled.Version).IsEqualTo("2.0.0");
        await Assert.That(uninstalled.RemoveData).IsTrue();
    }

    /// <summary>
    /// 验证启用禁用事件负载
    /// </summary>
    [Test]
    public async Task EnabledAndDisabledEvents_CarryId()
    {
        var enabled = new FurionPluginEnabledEvent("demo");
        var disabled = new FurionPluginDisabledEvent("demo");

        await Assert.That(enabled.PluginId).IsEqualTo("demo");
        await Assert.That(disabled.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证激活停用事件负载
    /// </summary>
    [Test]
    public async Task ActivatedAndDeactivatedEvents_CarryId()
    {
        var activated = new FurionPluginActivatedEvent("demo");
        var deactivated = new FurionPluginDeactivatedEvent("demo");

        await Assert.That(activated.PluginId).IsEqualTo("demo");
        await Assert.That(deactivated.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证失败事件负载
    /// </summary>
    [Test]
    public async Task FailedEvent_CarriesIdAndError()
    {
        var failed = new FurionPluginFailedEvent("demo", "boom");

        await Assert.That(failed.PluginId).IsEqualTo("demo");
        await Assert.That(failed.Error).IsEqualTo("boom");
    }
}
