// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 清单多语言覆盖文件命名规则的测试
/// </summary>
/// <remarks>
/// 拼写与识别必须来自同一处规则，基清单文件不能当成覆盖文件。
/// 宿主解析、安装校验与本地化读取都依赖这两条语义。
/// </remarks>
public sealed class FurionManifestLocalizationFileTests
{
    /// <summary>
    /// 验证按文化名拼出的文件名
    /// </summary>
    [Test]
    public async Task Name_BuildsRuleCompliantFileName()
    {
        await Assert.That(FurionManifestLocalizationFile.Name("zh-Hans")).IsEqualTo("furion-plugin.zh-Hans.json");
    }

    /// <summary>
    /// 验证拼出的文件名能被识别回原文化名
    /// </summary>
    [Test]
    public async Task TryParse_RoundTripsCulture()
    {
        var parsed = FurionManifestLocalizationFile.TryParse(FurionManifestLocalizationFile.Name("zh-Hans"), out var culture);

        await Assert.That(parsed).IsTrue();
        await Assert.That(culture).IsEqualTo("zh-Hans");
    }

    /// <summary>
    /// 验证基清单文件不被当成覆盖文件
    /// </summary>
    /// <remarks>
    /// 基清单名同样以清单名前缀开头并以 .json 结尾，识别时必须排除。
    /// </remarks>
    [Test]
    public async Task TryParse_BaseManifest_IsRejected()
    {
        var parsed = FurionManifestLocalizationFile.TryParse(FurionDefaults.ManifestFileName, out var culture);

        await Assert.That(parsed).IsFalse();
        await Assert.That(culture).IsEqualTo(string.Empty);
    }

    /// <summary>
    /// 验证识别不区分大小写
    /// </summary>
    [Test]
    public async Task TryParse_CaseInsensitive()
    {
        var parsed = FurionManifestLocalizationFile.TryParse("FURION-PLUGIN.EN-US.JSON", out var culture);

        await Assert.That(parsed).IsTrue();
        await Assert.That(culture).IsEqualTo("EN-US");
    }

    /// <summary>
    /// 验证缺少文化名的文件名被拒绝
    /// </summary>
    [Test]
    public async Task TryParse_EmptyCulture_IsRejected()
    {
        await Assert.That(FurionManifestLocalizationFile.TryParse("furion-plugin..json", out _)).IsFalse();
    }

    /// <summary>
    /// 验证其他文件名不被当成覆盖文件
    /// </summary>
    /// <param name="name">名称</param>
    [Test]
    [Arguments("plugin.json")]
    [Arguments("furion-plugin.zh-Hans.txt")]
    [Arguments("furion-plugin.zh-Hans.zip")]
    public async Task TryParse_OtherNames_AreRejected(string name)
    {
        await Assert.That(FurionManifestLocalizationFile.TryParse(name, out _)).IsFalse();
    }
}
