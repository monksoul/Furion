// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 插件清单标签字段的解析与校验测试
/// </summary>
/// <remarks>
/// 覆盖默认值、端点规范化后的保留与各条非法形态。
/// 标签是搜索与分类口径，不参与装载与授权判定。
/// </remarks>
public sealed class FurionPluginManifestTagTests
{
    /// <summary>
    /// 验证标签按声明原样保留
    /// </summary>
    [Test]
    public async Task Parse_Tags_ReturnsDeclaredValues()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll", "tags": ["search", "分类"] }
            """);

        await Assert.That(manifest.Tags).IsEquivalentTo(["search", "分类"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证缺失标签声明时默认为空
    /// </summary>
    [Test]
    public async Task Parse_MissingTags_ReturnsEmpty()
    {
        var manifest = FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll" }""");

        await Assert.That(manifest.Tags).IsEmpty();
    }

    /// <summary>
    /// 验证标签经端点规范化后保留
    /// </summary>
    [Test]
    public async Task Parse_Tags_ArePreservedWithEndpoints()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "demo.dll",
              "tags": ["search"],
              "endpoints": [ { "method": "GET", "path": "/ping", "text": "pong", "anonymous": true } ]
            }
            """);

        await Assert.That(manifest.Tags).IsEquivalentTo(["search"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证空白标签被拒绝
    /// </summary>
    /// <param name="tag">非法标签</param>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("\t")]
    public async Task Validate_BlankTag_CollectsError(string tag)
    {
        var errors = FurionPluginManifestParser.Validate(Manifest([tag]));

        await Assert.That(errors).Contains(error => error.Contains("tags entry is required", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证首尾带空白的标签被拒绝
    /// </summary>
    /// <param name="tag">非法标签</param>
    [Test]
    [Arguments(" search")]
    [Arguments("search ")]
    [Arguments(" search ")]
    public async Task Validate_TagWithSurroundingWhitespace_CollectsError(string tag)
    {
        var errors = FurionPluginManifestParser.Validate(Manifest([tag]));

        await Assert.That(errors).Contains(error => error.Contains("leading or trailing whitespace", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证忽略大小写重复的标签被拒绝
    /// </summary>
    [Test]
    public async Task Validate_DuplicateTag_CollectsError()
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(["Search", "search"]));

        await Assert.That(errors).Contains(error => error.StartsWith("Duplicate tag", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证超长标签被拒绝
    /// </summary>
    [Test]
    public async Task Validate_OversizedTag_CollectsError()
    {
        var tag = new string('x', FurionDefaults.MaxManifestTagLength + 1);
        var errors = FurionPluginManifestParser.Validate(Manifest([tag]));

        await Assert.That(errors).Contains(error => error.Contains(FurionDefaults.MaxManifestTagLength.ToString(), StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证标签条目数超限被拒绝
    /// </summary>
    [Test]
    public async Task Validate_TooManyTags_CollectsError()
    {
        var tags = Enumerable.Range(0, FurionDefaults.MaxManifestTags + 1).Select(index => "tag" + index).ToArray();
        var errors = FurionPluginManifestParser.Validate(Manifest(tags));

        await Assert.That(errors).Contains(error => error.Contains("at most " + FurionDefaults.MaxManifestTags, StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证标签集合为空值时按集合错误拒绝
    /// </summary>
    [Test]
    public async Task Parse_NullTags_ThrowsInvalidManifest()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("""
            { "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll", "tags": null }
            """)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("tags must not be null", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证标签集合项为空值时按集合项错误拒绝
    /// </summary>
    [Test]
    public async Task Parse_NullTagItem_ThrowsInvalidManifest()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("""
            { "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll", "tags": [null] }
            """)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("tags[0] must not be null", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证多语言覆盖文件声明标签被拒绝
    /// </summary>
    [Test]
    public async Task Parse_TagsInLocalizationOverlay_IsRejected()
    {
        var baseManifest = FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll" }""");

        await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{ "tags": ["search"] }""", "en", baseManifest))
            .ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 构建带标签声明的清单
    /// </summary>
    /// <param name="tags">标签清单</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest Manifest(IReadOnlyList<string> tags) => new()
    {
        Id = "demo",
        Name = "演示",
        Version = "1.0.0",
        Entry = "demo.dll",
        Tags = tags
    };
}
