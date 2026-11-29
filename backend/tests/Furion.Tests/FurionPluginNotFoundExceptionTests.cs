// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件不存在异常的类型测试
/// </summary>
/// <remarks>
/// 异常携带冻结错误码、消息与插件标识。
/// </remarks>
public sealed class FurionPluginNotFoundExceptionTests
{
    /// <summary>
    /// 验证异常码、消息与插件标识
    /// </summary>
    [Test]
    public async Task Constructor_SetsCodeMessageAndPluginId()
    {
        var exception = new FurionPluginNotFoundException("demo");

        await Assert.That(exception.Code).IsEqualTo("plugin.not_found");
        await Assert.That(exception.Message).Contains("demo");
        await Assert.That(exception.PluginId).IsEqualTo("demo");
    }
}
