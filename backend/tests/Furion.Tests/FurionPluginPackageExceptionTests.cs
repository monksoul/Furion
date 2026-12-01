// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件包异常工厂的错误码测试
/// </summary>
/// <remarks>
/// 各工厂方法写入对应的冻结错误码与明细。
/// </remarks>
public sealed class FurionPluginPackageExceptionTests
{
    /// <summary>
    /// 验证清单校验失败的错误码与明细
    /// </summary>
    [Test]
    public async Task InvalidManifest_SetsCodeAndDetails()
    {
        var exception = FurionPluginPackageException.InvalidManifest(["e1", "e2"]);

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).IsEquivalentTo(["e1", "e2"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证明细为空时抛出参数空异常
    /// </summary>
    [Test]
    public async Task InvalidManifest_Null_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginPackageException.InvalidManifest(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("details");
    }

    /// <summary>
    /// 验证缺少清单的错误码与消息
    /// </summary>
    [Test]
    public async Task ManifestNotFound_SetsCodeAndMessage()
    {
        var exception = FurionPluginPackageException.ManifestNotFound();

        await Assert.That(exception.Code).IsEqualTo("plugin.package.manifest_not_found");
        await Assert.That(exception.Message).Contains("furion-plugin.json");
        await Assert.That((IReadOnlyList<string>)exception.Details!).IsEmpty();
    }

    /// <summary>
    /// 验证包非法的错误码、消息与空明细
    /// </summary>
    [Test]
    public async Task InvalidPackage_SetsCodeMessageAndEmptyDetails()
    {
        var exception = FurionPluginPackageException.InvalidPackage("bad zip");

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains("bad zip");
        await Assert.That((IReadOnlyList<string>)exception.Details!).IsEmpty();
    }

    /// <summary>
    /// 验证签名失败的错误码与消息
    /// </summary>
    [Test]
    public async Task SignatureInvalid_SetsCodeAndMessage()
    {
        var exception = FurionPluginPackageException.SignatureInvalid("demo", "signature mismatch");

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
        await Assert.That(exception.Message).Contains("demo");
        await Assert.That(exception.Message).Contains("signature mismatch");
        await Assert.That((IReadOnlyList<string>)exception.Details!).IsEmpty();
    }
}
