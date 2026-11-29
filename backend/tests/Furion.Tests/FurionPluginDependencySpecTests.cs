// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件依赖声明的约束解析与形态测试
/// </summary>
/// <remarks>
/// 覆盖字符串形态的上下限组合、对象形态的字段校验、约束描述、规范化输出与满足判定。
/// 依赖的 JSON 转换器单列一组用例，覆盖空值归一、字符串与对象两种元素形态与写出回环。
/// </remarks>
public sealed class FurionPluginDependencySpecTests
{
    /// <summary>
    /// 只写插件标识时不限制版本
    /// </summary>
    [Test]
    public async Task Parse_IdOnly_LeavesBothBoundsOpen()
    {
        var dependency = FurionPluginDependency.Parse("acme-greeter");

        await Assert.That(dependency.Id).IsEqualTo("acme-greeter");
        await Assert.That(dependency.MinimumVersion).IsNull();
        await Assert.That(dependency.MaximumVersion).IsNull();
        await Assert.That(dependency.ConstraintDescription).IsEqualTo("any version");
        await Assert.That(dependency.ToString()).IsEqualTo("acme-greeter");
        await Assert.That(dependency.IsObjectForm).IsFalse();
    }

    /// <summary>
    /// 只写下限或只写上限时另一侧保持开放
    /// </summary>
    /// <param name="spec">依赖声明文本</param>
    /// <param name="expected">期望的规范化输出</param>
    /// <param name="description">期望的约束描述</param>
    [Test]
    [Arguments("acme-greeter>=1.0.0", "acme-greeter>=1.0.0", ">=1.0.0")]
    [Arguments("acme-greeter<2.0.0", "acme-greeter<2.0.0", "<2.0.0")]
    [Arguments("acme-greeter>=1.0.0<2.0.0", "acme-greeter>=1.0.0<2.0.0", ">=1.0.0 <2.0.0")]
    public async Task Parse_BoundedSpecs_NormalizeAsDocumented(string spec, string expected, string description)
    {
        var dependency = FurionPluginDependency.Parse(spec);

        await Assert.That(dependency.ToString()).IsEqualTo(expected);
        await Assert.That(dependency.ConstraintDescription).IsEqualTo(description);
    }

    /// <summary>
    /// 非法声明各自被拒
    /// </summary>
    /// <param name="spec">依赖声明文本</param>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("Bad_Id>=1.0.0")]
    [Arguments("acme-greeter>=abc")]
    [Arguments("acme-greeter<abc")]
    [Arguments("acme-greeter>=2.0.0<1.0.0")]
    [Arguments("acme-greeter>=1.0.0<1.0.0")]
    public async Task Parse_InvalidSpecs_Throw(string spec)
        => await Assert.That(() => FurionPluginDependency.Parse(spec)).ThrowsExactly<ArgumentException>();

    /// <summary>
    /// 满足判定的边界分别为含下限与不含上限
    /// </summary>
    /// <param name="installed">已安装版本</param>
    /// <param name="expected">是否满足</param>
    [Test]
    [Arguments("0.9.9", false)]
    [Arguments("1.0.0", true)]
    [Arguments("1.5.0", true)]
    [Arguments("1.9.9", true)]
    [Arguments("2.0.0", false)]
    public async Task IsSatisfiedBy_MinimumInclusiveMaximumExclusive(string installed, bool expected)
    {
        var dependency = FurionPluginDependency.Parse("acme-greeter>=1.0.0<2.0.0");

        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse(installed))).IsEqualTo(expected);
    }

    /// <summary>
    /// 两端都不限制时未安装版本也算满足，限制任一端时未安装版本不满足
    /// </summary>
    [Test]
    public async Task IsSatisfiedBy_MissingInstalledVersion_DependsOnBounds()
    {
        await Assert.That(FurionPluginDependency.Parse("acme-greeter").IsSatisfiedBy(null)).IsTrue();
        await Assert.That(FurionPluginDependency.Parse("acme-greeter>=1.0.0").IsSatisfiedBy(null)).IsFalse();
        await Assert.That(FurionPluginDependency.Parse("acme-greeter<2.0.0").IsSatisfiedBy(null)).IsFalse();
    }

    /// <summary>
    /// 对象形态要求 id 必填并支持可选的版本与参数
    /// </summary>
    [Test]
    public async Task Parse_ObjectForm_CarriesVersionAndOptions()
    {
        using var document = JsonDocument.Parse("""
            { "id": "acme-greeter", "version": ">=1.0.0<2.0.0", "options": { "mode": "strict" } }
            """);

        var dependency = FurionPluginDependency.Parse(document.RootElement);

        await Assert.That(dependency.IsObjectForm).IsTrue();
        await Assert.That(dependency.Id).IsEqualTo("acme-greeter");
        await Assert.That(dependency.VersionSpec).IsEqualTo(">=1.0.0<2.0.0");
        await Assert.That(dependency.ConstraintDescription).IsEqualTo(">=1.0.0 <2.0.0");
        await Assert.That(dependency.Options!.Value.GetProperty("mode").GetString()).IsEqualTo("strict");
    }

    /// <summary>
    /// 对象形态省略 version 与 options 时两者都为空
    /// </summary>
    [Test]
    public async Task Parse_ObjectFormWithoutOptionalFields_LeavesThemNull()
    {
        using var document = JsonDocument.Parse("""{ "id": "acme-greeter" }""");

        var dependency = FurionPluginDependency.Parse(document.RootElement);

        await Assert.That(dependency.VersionSpec).IsNull();
        await Assert.That(dependency.Options).IsNull();
        await Assert.That(dependency.MinimumVersion).IsNull();
    }

    /// <summary>
    /// 对象形态的空值字段按省略处理
    /// </summary>
    [Test]
    public async Task Parse_ObjectFormWithNullFields_AreTreatedAsAbsent()
    {
        using var document = JsonDocument.Parse("""{ "id": "acme-greeter", "version": null, "options": null }""");

        var dependency = FurionPluginDependency.Parse(document.RootElement);

        await Assert.That(dependency.VersionSpec).IsNull();
        await Assert.That(dependency.Options).IsNull();
    }

    /// <summary>
    /// 非字符串非对象的节点被拒
    /// </summary>
    [Test]
    public async Task Parse_NonStringNonObjectNode_Throws()
    {
        using var document = JsonDocument.Parse("""[1, 2]""");

        var exception = (await Assert.That(() => FurionPluginDependency.Parse(document.RootElement)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("element");
    }

    /// <summary>
    /// 对象形态的字段类型与必填各自被校验
    /// </summary>
    /// <param name="json">依赖节点 JSON</param>
    [Test]
    [Arguments("""{ "version": ">=1.0.0" }""")]
    [Arguments("""{ "id": "" }""")]
    [Arguments("""{ "id": 7 }""")]
    [Arguments("""{ "id": "acme-greeter", "version": 7 }""")]
    [Arguments("""{ "id": "acme-greeter", "options": "strict" }""")]
    [Arguments("""{ "id": "Bad_Id" }""")]
    public async Task Parse_InvalidObjectForm_Throws(string json)
    {
        using var document = JsonDocument.Parse(json);

        await Assert.That(() => FurionPluginDependency.Parse(document.RootElement)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 依赖数组转换器按元素形态读写
    /// </summary>
    [Test]
    public async Task Converter_RoundTripsStringAndObjectElements()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new FurionPluginDependencyJsonConverter());

        var dependencies = JsonSerializer.Deserialize<IReadOnlyList<FurionPluginDependency>>("""
            ["acme-greeter>=1.0.0", { "id": "acme-store", "version": "<2.0.0", "options": { "readonly": true } }]
            """, options)!;

        await Assert.That(dependencies).Count().IsEqualTo(2);
        await Assert.That(dependencies[0].IsObjectForm).IsFalse();
        await Assert.That(dependencies[1].IsObjectForm).IsTrue();

        var serialized = JsonSerializer.Serialize(dependencies, options);
        var roundTripped = JsonSerializer.Deserialize<IReadOnlyList<FurionPluginDependency>>(serialized, options)!;

        await Assert.That(serialized).StartsWith("[\"acme-greeter");
        await Assert.That(serialized).Contains("\"id\":\"acme-store\"");
        await Assert.That(serialized).Contains("readonly");
        await Assert.That(roundTripped).Count().IsEqualTo(dependencies.Count);
        await Assert.That(roundTripped[0].ToString()).IsEqualTo(dependencies[0].ToString());
        await Assert.That(roundTripped[1].ConstraintDescription).IsEqualTo(dependencies[1].ConstraintDescription);
        await Assert.That(roundTripped[1].Options!.Value.GetProperty("readonly").GetBoolean()).IsEqualTo(dependencies[1].Options!.Value.GetProperty("readonly").GetBoolean());
    }

    /// <summary>
    /// 依赖数组显式写成空引用时归一为空列表
    /// </summary>
    [Test]
    public async Task Converter_NullArray_ReturnsEmptyList()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new FurionPluginDependencyJsonConverter());

        var dependencies = JsonSerializer.Deserialize<IReadOnlyList<FurionPluginDependency>>("null", options);

        await Assert.That(dependencies).IsNotNull();
        await Assert.That(dependencies).IsEmpty();
    }

    /// <summary>
    /// 依赖数组不是数组形态时转换器抛出 JSON 异常
    /// </summary>
    [Test]
    public async Task Converter_NonArrayToken_Throws()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new FurionPluginDependencyJsonConverter());

        await Assert.That(() => JsonSerializer.Deserialize<IReadOnlyList<FurionPluginDependency>>("42", options)).ThrowsExactly<JsonException>();
    }

    /// <summary>
    /// 对象形态写出时省略空的 version 与 options
    /// </summary>
    [Test]
    public async Task Converter_ObjectFormWithoutOptionalFields_WritesIdOnly()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new FurionPluginDependencyJsonConverter());
        IReadOnlyList<FurionPluginDependency> dependencies = [new FurionPluginDependency { Id = "acme-greeter", IsObjectForm = true }];

        await Assert.That(JsonSerializer.Serialize(dependencies, options)).IsEqualTo("""[{"id":"acme-greeter"}]""");
    }

    /// <summary>
    /// 依赖数组写成空引用时转换器写出 JSON null 而不是抛异常
    /// </summary>
    [Test]
    public async Task Converter_NullValue_WritesNull()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new FurionPluginDependencyJsonConverter());

        await Assert.That(JsonSerializer.Serialize<IReadOnlyList<FurionPluginDependency>?>(null, options)).IsEqualTo("null");
    }

    /// <summary>
    /// 元素声明非法时转换器抛出 JSON 异常而不是参数异常
    /// </summary>
    /// <param name="json">依赖数组 JSON</param>
    [Test]
    [Arguments("""[1]""")]
    [Arguments("""[{"version":"&gt;=1.0.0"}]""")]
    [Arguments("""[{"id":"Bad_Id"}]""")]
    public async Task Converter_InvalidElement_ThrowsJsonException(string json)
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new FurionPluginDependencyJsonConverter());

        await Assert.That(() => JsonSerializer.Deserialize<IReadOnlyList<FurionPluginDependency>>(json, options)).ThrowsExactly<JsonException>();
    }
}
