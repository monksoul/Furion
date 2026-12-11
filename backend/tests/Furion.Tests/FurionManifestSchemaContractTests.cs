// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件清单 schema 与解析器同源测试
/// </summary>
/// <remarks>
/// schema 只供编辑期补全，边界必须与安装期解析器一致。
/// </remarks>
public sealed class FurionManifestSchemaContractTests
{
    /// <summary>
    /// 验证 schema 对解析器拒绝未知成员的节点同样禁止未知成员
    /// </summary>
    [Test]
    public async Task Schema_DisallowsUnknownMembersWhereParserDoes()
    {
        using var document = JsonDocument.Parse(FurionPluginManifestSchema.Text);
        var definitions = document.RootElement.GetProperty("$defs");

        foreach (var name in new[] { "endpoint", "process", "signature", "processPort" })
        {
            var definition = definitions.GetProperty(name);
            var disallowed = definition.TryGetProperty("additionalProperties", out var value) && value.ValueKind is JsonValueKind.False;

            await Assert.That(disallowed).IsTrue()
                .Because($"$defs.{name} must reject unknown members because the parser uses JsonUnmappedMemberHandling.Disallow");
        }
    }

    /// <summary>
    /// 验证超过 schema 上限的管理契约数量被解析器拒绝
    /// </summary>
    [Test]
    public async Task Parse_AdministrationContractsExceedSchemaLimit_Rejected()
    {
        var contracts = string.Join(',', Enumerable.Range(1, 65).Select(index => $"\"Furion.Contracts.Type{index}\""));
        var json = $$"""
            { "id": "demo", "name": "demo", "version": "1.0.0", "entry": "Demo.dll", "administrationContracts": [{{contracts}}] }
            """;

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;

        var details = (IReadOnlyList<string>)exception.Details!;
        await Assert.That(details).Contains(detail => detail.Contains("administrationContracts", StringComparison.Ordinal) && detail.Contains("64", StringComparison.Ordinal))
            .Because("the parser must enforce the same 64-entry cap the schema declares");
    }
}
