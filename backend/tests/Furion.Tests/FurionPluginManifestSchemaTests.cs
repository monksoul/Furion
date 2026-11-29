// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Furion.Tests;

/// <summary>
/// 插件清单 JSON Schema 对齐测试
/// </summary>
/// <remarks>
/// Schema 字段与清单类型保持同步。
/// 字段不一致时对应测试失败。
/// </remarks>
public sealed class FurionPluginManifestSchemaTests
{
    /// <summary>
    /// 内嵌的清单 JSON Schema 文档
    /// </summary>
    private static readonly JsonDocument s_schemaDocument = JsonDocument.Parse(FurionPluginManifestSchema.Text);

    /// <summary>
    /// 契约类型与 Schema 节点的对应关系
    /// </summary>
    public static IEnumerable<(Type Type, string? Definition)> ShapeCases()
    {
        yield return (typeof(FurionPluginManifest), null!);
        yield return (typeof(FurionPluginContact), "contact");
        yield return (typeof(FurionPluginEndpoint), "endpoint");
        yield return (typeof(FurionPluginFrontend), "frontend");
        yield return (typeof(FurionPluginSignature), "signature");
        yield return (typeof(FurionPluginLicensing), "licensing");
        yield return (typeof(FurionPluginProcess), "process");
        yield return (typeof(FurionPluginProcessHealth), "processHealth");
        yield return (typeof(FurionPluginProcessShutdown), "processShutdown");
        yield return (typeof(FurionPluginProcessPort), "processPort");
    }

    /// <summary>
    /// 清单模型用默认 JSON 选项往返时保持 Schema 的 camelCase 字段名
    /// </summary>
    /// <remarks>
    /// 默认序列化不能写出 PascalCase，默认反序列化也不能拒绝标准 camelCase 清单。
    /// </remarks>
    [Test]
    public async Task Manifest_DefaultJsonSerializer_RoundTripsSchemaFieldNames()
    {
        const string json = """
        {
          "id": "demo",
          "name": "Demo",
          "version": "1.0.0",
          "entry": "Demo.dll",
          "frontend": { "path": "wwwroot", "entry": "index.html" },
          "endpoints": [ { "method": "GET", "path": "/ping", "text": "pong", "anonymous": false } ]
        }
        """;

        var manifest = FurionPluginManifestParser.Parse(json);
        var serialized = JsonSerializer.Serialize(manifest);
        using var document = JsonDocument.Parse(serialized);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("id").GetString()).IsEqualTo("demo");
        await Assert.That(root.GetProperty("frontend").GetProperty("path").GetString()).IsEqualTo("wwwroot");
        await Assert.That(root.GetProperty("endpoints")[0].GetProperty("method").GetString()).IsEqualTo("GET");
        await Assert.That(root.TryGetProperty("Id", out _)).IsFalse();
        await Assert.That(root.TryGetProperty("Endpoints", out _)).IsFalse();

        var roundTripped = JsonSerializer.Deserialize<FurionPluginManifest>(serialized);
        await Assert.That(roundTripped).IsNotNull();
        await Assert.That(roundTripped.Id).IsEqualTo("demo");
        await Assert.That(roundTripped.Frontend?.Path).IsEqualTo("wwwroot");
        await Assert.That((await Assert.That(roundTripped.Endpoints).HasSingleItem())!.Method).IsEqualTo("GET");
    }

    /// <summary>
    /// Schema 属性集合与契约类型公共属性一致
    /// </summary>
    /// <param name="type">契约类型</param>
    /// <param name="definition">Schema 定义名，空表示清单根节点</param>
    [Test]
    [MethodDataSource(nameof(ShapeCases))]
    public async Task Schema_Properties_MatchContractType(Type type, string? definition)
    {
        var expected = type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanWrite)
            .Select(JsonPropertyName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        var properties = definition is null
            ? s_schemaDocument.RootElement.GetProperty("properties")
            : s_schemaDocument.RootElement.GetProperty("$defs").GetProperty(definition).GetProperty("properties");

        var actual = properties
            .EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>
    /// Schema 是合法的 draft 2020-12 文档
    /// </summary>
    [Test]
    public async Task Schema_Is_Valid_Draft202012()
    {
        var root = s_schemaDocument.RootElement;
        await Assert.That(root.GetProperty("$schema").GetString()).IsEqualTo("https://json-schema.org/draft/2020-12/schema");
        await Assert.That(root.GetProperty("type").GetString()).IsEqualTo("object");
    }

    /// <summary>
    /// 根节点必填标识名称版本
    /// </summary>
    [Test]
    public async Task Schema_Root_Requires_Id_Name_Version()
    {
        var required = StringValues(s_schemaDocument.RootElement.GetProperty("required"));
        await Assert.That(required).IsEquivalentTo(["id", "name", "version"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 依赖对象形态只含标识版本选项三键
    /// </summary>
    [Test]
    public async Task Schema_DependencyObjectForm_Has_Id_Version_Options()
    {
        var variants = s_schemaDocument.RootElement.GetProperty("$defs").GetProperty("dependency").GetProperty("oneOf");
        var objectForm = variants.EnumerateArray()
            .First(element => element.ValueKind == JsonValueKind.Object
                && element.TryGetProperty("type", out var typeToken)
                && typeToken.GetString() == "object");

        var keys = objectForm.GetProperty("properties")
            .EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
        await Assert.That(keys).IsEquivalentTo(["id", "options", "version"], CollectionOrdering.Matching);

        var required = StringValues(objectForm.GetProperty("required"));
        await Assert.That(required).IsEquivalentTo(["id"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 所有必填字段都在属性集合内
    /// </summary>
    [Test]
    public async Task Schema_Required_Fields_Are_Declared_Properties()
    {
        foreach (var node in EnumerateNodes(s_schemaDocument.RootElement))
        {
            if (node.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!node.TryGetProperty("required", out var required) || required.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            if (!node.TryGetProperty("properties", out var properties))
            {
                continue;
            }

            var declared = properties.EnumerateObject()
                .Select(property => property.Name)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var fieldName in StringValues(required))
            {
                await Assert.That(declared.Contains(fieldName)).IsTrue().Because($"Required field {fieldName} is not declared in the property set.");
            }
        }
    }

    /// <summary>
    /// 所有本地引用都指向已声明定义
    /// </summary>
    [Test]
    public async Task Schema_Refs_Resolve_To_Definitions()
    {
        var definitions = s_schemaDocument.RootElement.GetProperty("$defs")
            .EnumerateObject()
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);
        const string prefix = "#/$defs/";

        foreach (var node in EnumerateNodes(s_schemaDocument.RootElement))
        {
            if (node.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!node.TryGetProperty("$ref", out var reference) || reference.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var target = reference.GetString();
            await Assert.That(target).IsNotNull();
            await Assert.That(target).StartsWith(prefix);
            await Assert.That(definitions.Contains(target[prefix.Length..])).IsTrue().Because($"Reference {target} has no matching definition.");
        }
    }

    /// <summary>
    /// 读取字符串数组的全部值
    /// </summary>
    /// <param name="array">JSON 数组元素</param>
    /// <returns>字符串值列表</returns>
    private static List<string> StringValues(JsonElement array) =>
        [.. array.EnumerateArray().Select(element => element.GetString()!)];

    /// <summary>
    /// 取属性序列化后的 JSON 字段名
    /// </summary>
    /// <param name="property">属性信息</param>
    /// <returns>显式重命名优先，无重命名时取小驼峰名</returns>
    private static string JsonPropertyName(PropertyInfo property)
    {
        var attribute = property.GetCustomAttribute<JsonPropertyNameAttribute>();
        if (attribute is not null)
        {
            return attribute.Name;
        }

        var name = property.Name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>
    /// Schema 与运行时校验口径一致，签名版本等于运行时当前版本，依赖版本必须写区间，进程段没有单值重启策略
    /// </summary>
    /// <remarks>
    /// 运行时只接受 <see cref="IFurionPackageSignature.CurrentVersion"/>，也只接受带边界的版本区间。
    /// Schema 放宽会让编辑器放行必然被安装期拒绝的清单。
    /// </remarks>
    [Test]
    public async Task Schema_MatchesRuntimeSignatureAndDependencyRules()
    {
        var definitions = s_schemaDocument.RootElement.GetProperty("$defs");

        var signatureVersion = definitions.GetProperty("signature").GetProperty("properties").GetProperty("version");
        await Assert.That(signatureVersion.GetProperty("const").ValueKind).IsEqualTo(JsonValueKind.Number);
        await Assert.That(signatureVersion.GetProperty("const").GetInt32()).IsEqualTo(IFurionPackageSignature.CurrentVersion);

        var dependencyVersion = definitions.GetProperty("dependency").GetProperty("oneOf")[1].GetProperty("properties").GetProperty("version");
        var pattern = dependencyVersion.GetProperty("pattern").GetString();
        await Assert.That(pattern).IsNotNull();
        await Assert.That(">=1.0.0").Matches(pattern!);
        await Assert.That("<2.0.0").Matches(pattern!);
        await Assert.That(">=1.0.0<2.0.0").Matches(pattern!);
        await Assert.That("^1\\.0\\.0$").DoesNotMatch(pattern!);

        await Assert.That(definitions.GetProperty("process").GetProperty("properties").TryGetProperty("restartPolicy", out _)).IsFalse();
    }

    /// <summary>
    /// 深度遍历 JSON 节点
    /// </summary>
    /// <param name="element">起始节点</param>
    /// <returns>包含起始节点在内的全部节点</returns>
    private static IEnumerable<JsonElement> EnumerateNodes(JsonElement element)
    {
        yield return element;

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                foreach (var descendant in EnumerateNodes(property.Value))
                {
                    yield return descendant;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                foreach (var descendant in EnumerateNodes(item))
                {
                    yield return descendant;
                }
            }
        }
    }
}
