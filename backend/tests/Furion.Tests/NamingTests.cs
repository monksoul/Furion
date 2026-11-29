// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 公开契约命名测试
/// </summary>
/// <remarks>
/// 契约程序集里给插件作者使用的公开类型必须遵守统一命名。
/// 特性类型以 Attribute 结尾，代码使用时可省略该后缀而语义不变。
/// </remarks>
public sealed class NamingTests
{
    /// <summary>
    /// 验证契约程序集的全部公开特性都以 Attribute 结尾
    /// </summary>
    /// <remarks>
    /// 全量扫描契约程序集的导出类型，按是否继承 Attribute 判定特性。
    /// 继承 Attribute 却不带后缀的类型会让使用方困惑，直接判失败。
    /// </remarks>
    [Test]
    public async Task PublicAttributes_AllEndWithAttributeSuffix()
    {
        var attributeTypes = typeof(FurionDefaults).Assembly.GetExportedTypes()
            .Where(static type => type.IsSubclassOf(typeof(Attribute)))
            .ToArray();
        var missingSuffix = attributeTypes
            .Where(static type => !type.Name.EndsWith("Attribute", StringComparison.Ordinal))
            .Select(static type => type.FullName ?? type.Name)
            .ToArray();

        await Assert.That(attributeTypes).IsNotEmpty();
        await Assert.That(missingSuffix).IsEmpty().Because("every public attribute type in the contracts assembly must end with the Attribute suffix");
    }
}
