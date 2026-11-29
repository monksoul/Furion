// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件依赖声明的值语义测试
/// </summary>
/// <remarks>
/// 依赖声明的 options 是 JSON 内容，同内容不同解析结果必须判定为相等。
/// </remarks>
public sealed class FurionDependencyContractTests
{
    /// <summary>
    /// 验证 options 参与内容相等而不是引用相等
    /// </summary>
    [Test]
    public async Task OptionsEquality_IsStructural()
    {
        var first = Parse("""{ "id": "furion-sqlite", "version": ">=6.0.0", "options": { "mode": "strict", "retries": 2 } }""");
        var second = Parse("""{ "id": "furion-sqlite", "version": ">=6.0.0", "options": { "mode": "strict", "retries": 2 } }""");
        var different = Parse("""{ "id": "furion-sqlite", "version": ">=6.0.0", "options": { "mode": "lenient" } }""");

        await Assert.That(first).IsEqualTo(second)
            .Because("two dependencies with the same JSON options content must be equal");
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode())
            .Because("equal values must have equal hash codes");
        await Assert.That(first.Equals(different)).IsFalse();
    }

    /// <summary>
    /// 解析单条依赖声明 JSON
    /// </summary>
    /// <param name="json">依赖声明 JSON 文本</param>
    /// <returns>解析出的依赖声明</returns>
    private static FurionPluginDependency Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return FurionPluginDependency.Parse(document.RootElement);
    }
}
