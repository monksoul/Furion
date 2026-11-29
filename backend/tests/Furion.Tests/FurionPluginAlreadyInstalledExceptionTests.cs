// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件已安装异常的测试
/// </summary>
/// <remarks>
/// 异常码固定为 plugin.already_installed。
/// 消息与属性带上插件标识和已安装版本。
/// </remarks>
public sealed class FurionPluginAlreadyInstalledExceptionTests
{
    /// <summary>
    /// 验证异常码、消息、插件标识与已安装版本
    /// </summary>
    [Test]
    public async Task Constructor_SetsCodeMessageAndProperties()
    {
        var exception = new FurionPluginAlreadyInstalledException("demo", "1.0.0");

        await Assert.That(exception.Code).IsEqualTo("plugin.already_installed");
        await Assert.That(exception.Message).Contains("demo");
        await Assert.That(exception.PluginId).IsEqualTo("demo");
        await Assert.That(exception.InstalledVersion).IsEqualTo("1.0.0");
    }
}
