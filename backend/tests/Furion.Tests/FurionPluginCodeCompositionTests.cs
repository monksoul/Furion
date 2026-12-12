// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;

namespace Furion.Tests;

/// <summary>
/// 插件权限码与错误码组合实现测试
/// </summary>
/// <remarks>
/// 权限码与错误码共用同一组合实现，并校验插件标识合法性。
/// </remarks>
public sealed class FurionPluginCodeCompositionTests
{
    /// <summary>
    /// 验证权限码与错误码组合结果一致
    /// </summary>
    [Test]
    public async Task PermissionAndErrorCode_ShareSameComposition()
    {
        var permission = FurionPluginCodeQualifier.Qualify("acme-orders", "orders.read");
        var errorCode = FurionPluginCodeQualifier.Qualify("acme-orders", "orders.read");

        await Assert.That(permission).IsEqualTo("acme-orders.orders.read");
        await Assert.That(errorCode).IsEqualTo(permission);
        await Assert.That(FurionPluginCodeQualifier.Qualify("acme-orders", "acme-orders.orders.read")).IsEqualTo(permission);
        await Assert.That(FurionPluginCodeQualifier.Qualify(null, "host.read")).IsEqualTo("host.read");
    }

    /// <summary>
    /// 验证非法插件标识被拒绝
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    [Test]
    [Arguments("Acme-Orders")]
    [Arguments("acme_orders")]
    [Arguments("acme--orders")]
    public async Task Qualify_RejectsInvalidPluginId(string pluginId)
    {
        await Assert.That(() => FurionPluginCodeQualifier.Qualify(pluginId, "orders.read")).ThrowsExactly<ArgumentException>();
        await Assert.That(() => FurionPluginCodeQualifier.Qualify(pluginId, "entry_missing")).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证空白短码被拒绝
    /// </summary>
    [Test]
    public async Task Qualify_RejectsBlankCode()
    {
        await Assert.That(() => FurionPluginCodeQualifier.Qualify("acme-orders", " ")).ThrowsExactly<ArgumentException>();
        await Assert.That(() => FurionPluginCodeQualifier.Qualify("acme-orders", " ")).ThrowsExactly<ArgumentException>();
    }
}
