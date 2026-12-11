// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;

namespace Furion.Tests;

/// <summary>
/// 插件标识合法性校验测试
/// </summary>
/// <remarks>
/// 标识只允许小写字母、数字与连字符，且不能以连字符开头或结尾。
/// 长度上限见 <see cref="FurionPluginIds.MaxLength" />。
/// </remarks>
public sealed class FurionPluginIdsTests
{
    /// <summary>
    /// 验证空值返回假
    /// </summary>
    [Test]
    public async Task IsValid_Null_ReturnsFalse() => await Assert.That(FurionPluginIds.IsValid(null)).IsFalse();

    /// <summary>
    /// 验证合法标识返回真
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    [Test]
    [Arguments("furion")]
    [Arguments("a")]
    [Arguments("furion-sqlite")]
    [Arguments("a-b-c1")]
    public async Task IsValid_ValidIds_ReturnsTrue(string pluginId) => await Assert.That(FurionPluginIds.IsValid(pluginId)).IsTrue();

    /// <summary>
    /// 验证非法标识返回假
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    [Test]
    [Arguments("")]
    [Arguments("Furion")]
    [Arguments("-furion")]
    [Arguments("furion-")]
    [Arguments("furion_data")]
    [Arguments("furion data")]
    [Arguments("furion.data")]
    [Arguments("1.0")]
    public async Task IsValid_InvalidIds_ReturnsFalse(string pluginId) => await Assert.That(FurionPluginIds.IsValid(pluginId)).IsFalse();

    /// <summary>
    /// 验证 Windows 保留设备名不被接受
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    [Test]
    [Arguments("con")]
    [Arguments("prn")]
    [Arguments("aux")]
    [Arguments("nul")]
    [Arguments("com1")]
    [Arguments("lpt1")]
    [Arguments("com9")]
    public async Task IsValid_WindowsReservedDeviceNames_ReturnsFalse(string pluginId) =>
        await Assert.That(FurionPluginIds.IsValid(pluginId)).IsFalse().Because("a Windows reserved device name cannot be used as an install directory name");

    /// <summary>
    /// 验证大脑账本占用的数据目录名被识别为保留名
    /// </summary>
    /// <param name="name">数据目录名</param>
    [Test]
    [Arguments("records")]
    [Arguments("management-audit")]
    [Arguments("dp-keys")]
    public async Task IsReservedDataDirectoryName_BrainOwnedDataDirectories_ReturnsTrue(string name) =>
        await Assert.That(FurionPluginIds.IsReservedDataDirectoryName(name)).IsTrue()
            .Because("the brain ledger owns these data directories and a plugin id must not collide with them");

    /// <summary>
    /// 验证最大长度标识合法，超长一个字符非法
    /// </summary>
    [Test]
    public async Task IsValid_LengthBoundary_Enforced()
    {
        await Assert.That(FurionPluginIds.IsValid(new string('a', FurionPluginIds.MaxLength))).IsTrue();
        await Assert.That(FurionPluginIds.IsValid(new string('a', FurionPluginIds.MaxLength + 1))).IsFalse();
    }
}
