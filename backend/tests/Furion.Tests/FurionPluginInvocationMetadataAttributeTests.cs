// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 插件调用限时元数据属性的公开面测试
/// </summary>
/// <remarks>
/// 关闭限时只留给框架，插件拿不到写入口。
/// 读取入口保持公开用于诊断与元数据消费。
/// </remarks>
public sealed class FurionPluginInvocationMetadataAttributeTests
{
    /// <summary>
    /// 验证 DisableTimeout 的写入器不是公开成员
    /// </summary>
    [Test]
    public async Task DisableTimeout_IsNotSettableFromPlugin()
    {
        var property = typeof(FurionPluginInvocationMetadataAttribute).GetProperty(nameof(FurionPluginInvocationMetadataAttribute.DisableTimeout));

        await Assert.That(property).IsNotNull();
        await Assert.That(property!.GetMethod?.IsPublic).IsTrue();
        await Assert.That(property.SetMethod is null || !property.SetMethod.IsPublic).IsTrue()
            .Because("plugins must not be able to turn off the invocation timeout gate");
    }

    /// <summary>
    /// 验证 Timeout 仍可由插件声明
    /// </summary>
    [Test]
    public async Task Timeout_IsSettableByPlugin()
    {
        var property = typeof(FurionPluginInvocationMetadataAttribute).GetProperty(nameof(FurionPluginInvocationMetadataAttribute.Timeout));

        await Assert.That(property?.SetMethod?.IsPublic).IsTrue();
    }
}
