// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 包签名值对象校验的测试
/// </summary>
/// <remarks>
/// 作者指纹统一归一化为大写十六进制，非法指纹构造即拒绝。
/// </remarks>
public sealed class FurionManifestSignatureTests
{
    /// <summary>
    /// 验证作者指纹归一化为大写
    /// </summary>
    /// <remarks>
    /// 清单校验负责 64 位十六进制格式。
    /// 本用例只锁定大小写归一化口径。
    /// </remarks>
    [Test]
    public async Task Fingerprint_IsNormalizedToUpperInvariant()
    {
        var signature = CreateSignature("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");

        await Assert.That(signature.Fingerprint).IsEqualTo("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")
            .Because("author fingerprints must be normalized to upper-case hexadecimal");
    }

    /// <summary>
    /// 创建一个只变化指纹的签名对象
    /// </summary>
    /// <param name="fingerprint">作者指纹</param>
    /// <returns>签名对象</returns>
    private static FurionPluginSignature CreateSignature(string fingerprint) => new()
    {
        Algorithm = IFurionPackageSignature.AlgorithmName,
        Fingerprint = fingerprint,
        Signer = "Acme",
        SignedAtUtc = DateTimeOffset.UnixEpoch,
        PublicKey = "AA==",
        Value = "AA=="
    };
}
