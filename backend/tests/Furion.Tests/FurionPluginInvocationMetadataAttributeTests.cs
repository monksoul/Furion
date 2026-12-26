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
/// 读取入口保持公开，供诊断与元数据读取。
/// </remarks>
public sealed class FurionPluginInvocationMetadataAttributeTests
{
    /// <summary>
    /// 验证关闭限时的写入器不是公开成员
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
    /// 验证插件可写入调用限时
    /// </summary>
    [Test]
    public async Task TimeoutSeconds_IsSettableByPlugin()
    {
        var property = typeof(FurionPluginInvocationMetadataAttribute).GetProperty(nameof(FurionPluginInvocationMetadataAttribute.TimeoutSeconds));

        await Assert.That(property?.SetMethod?.IsPublic).IsTrue();
    }

    /// <summary>
    /// 验证限时秒数可作特性命名参数
    /// </summary>
    [Test]
    public async Task TimeoutSeconds_IsValidAttributeArgument()
    {
        var property = typeof(FurionPluginInvocationMetadataAttribute).GetProperty(nameof(FurionPluginInvocationMetadataAttribute.TimeoutSeconds));
        var usage = typeof(FurionPluginInvocationMetadataAttribute).GetCustomAttribute<AttributeUsageAttribute>();

        await Assert.That(property?.PropertyType).IsEqualTo(typeof(int));
        await Assert.That(usage?.ValidOn).IsEqualTo(AttributeTargets.Class | AttributeTargets.Method);
    }
}
