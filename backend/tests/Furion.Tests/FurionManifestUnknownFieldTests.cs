// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 清单未知字段拒绝策略测试
/// </summary>
/// <remarks>
/// 根级未知字段一律拒绝。
/// 端点等安全关键嵌套段的未知字段同样拒绝，安全字段拼错即解析失败。
/// </remarks>
public sealed class FurionManifestUnknownFieldTests
{
    /// <summary>
    /// 验证根级未知字段与端点内安全字段拼错都会被拒绝
    /// </summary>
    [Test]
    public async Task RootUnknownFieldRejected_NestedSecurityFieldMisspellingRejected()
    {
        var rootTypo = """
            { "id": "demo", "name": "demo", "version": "1.0.0", "entry": "Demo.dll", "shaerdContracts": [] }
            """;
        var nestedTypo = """
            {
              "id": "demo",
              "name": "demo",
              "version": "1.0.0",
              "entry": "Demo.dll",
              "endpoints": [ { "method": "GET", "path": "/x", "text": "hi", "anonymous": true, "interopCaller": [ "caller" ] } ]
            }
            """;
        var valid = """
            {
              "id": "demo",
              "name": "demo",
              "version": "1.0.0",
              "entry": "Demo.dll",
              "endpoints": [ { "method": "GET", "path": "/x", "text": "hi", "anonymous": true } ]
            }
            """;

        await Assert.That(() => FurionPluginManifestParser.Parse(rootTypo)).Throws<FurionPluginPackageException>();
        await Assert.That(() => FurionPluginManifestParser.Parse(nestedTypo)).Throws<FurionPluginPackageException>();
        await Assert.That(FurionPluginManifestParser.Parse(valid).Endpoints).Count().IsEqualTo(1);
    }
}
