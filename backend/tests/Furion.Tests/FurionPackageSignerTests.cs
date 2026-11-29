// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 插件包签名器的测试
/// </summary>
/// <remarks>
/// 签名前先把清单 JSON 规范化，去掉 signature 字段并按名称排序。
/// 验签先比算法与指纹，再用公钥校验签名值，任一步不符都返回 false。
/// 空参数抛 ArgumentNullException。
/// </remarks>
public sealed class FurionPackageSignerTests
{
    /// <summary>
    /// 共享的签名器实例
    /// </summary>
    private static readonly FurionPackageSignatureProtocol s_signature = new();

    /// <summary>
    /// 验证规范化剔除签名并按名称排序
    /// </summary>
    [Test]
    public async Task Canonicalize_RemovesSignatureAndSortsKeys()
    {
        var json = """{"version":"1.0.0","signature":{"algorithm":"RSA-SHA256"},"id":"demo","frontend":{"b":2,"signature":"drop","a":1}}""";

        var canonical = s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion);

        await Assert.That(canonical).IsEqualTo("""{"frontend":{"a":1,"b":2},"id":"demo","version":"1.0.0"}""");
    }

    /// <summary>
    /// 验证规范化覆盖全部 JSON 值类型
    /// </summary>
    [Test]
    public async Task Canonicalize_HandlesAllValueKinds()
    {
        var json = """{"id":"demo","endpoints":[true,false,null,"s",2.5],"frontend":{"b":1,"a":[true,false,null,"s",2.5]}}""";

        var canonical = s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion);

        await Assert.That(canonical).IsEqualTo("""{"endpoints":[true,false,null,"s",2.5],"frontend":{"a":[true,false,null,"s",2.5],"b":1},"id":"demo"}""");
    }

    /// <summary>
    /// 验证空清单 JSON 抛出参数空异常
    /// </summary>
    [Test]
    public async Task Canonicalize_Null_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => s_signature.CreateCanonicalManifestJson(null!, IFurionPackageSignature.CurrentVersion)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("manifestJson");
    }

    /// <summary>
    /// 验证载荷拼接规则
    /// </summary>
    [Test]
    public async Task CreateSignaturePayload_WithAndWithoutEntryHash_Concatenates()
    {
        var payload = s_signature.CreateSignaturePayload("{}", "ABCD");
        var manifestOnly = s_signature.CreateSignaturePayload("{}", null);

        await Assert.That(payload).IsEqualTo("{}\nABCD");
        await Assert.That(manifestOnly).IsEqualTo("{}");
        var exception = (await Assert.That(() => s_signature.CreateSignaturePayload(null!, "ABCD")).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("canonicalManifestJson");
    }

    /// <summary>
    /// 验证入口哈希计算与空流校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ComputeEntrySha256HexAsync_KnownValue(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("dll"));

        var hash = await s_signature.ComputeEntrySha256HexAsync(stream, cancellationToken);

        await Assert.That(hash).IsEqualTo(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("dll"))));
        var exception = (await Assert.That(async () => await s_signature.ComputeEntrySha256HexAsync(null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("entryStream");
    }

    /// <summary>
    /// 验证签名往返验证通过
    /// </summary>
    [Test]
    public async Task Verify_RoundTrip_ReturnsTrue()
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("""{"id":"demo","name":"demo","version":"1.0.0"}""", IFurionPackageSignature.CurrentVersion);
        var signature = CreateSignature(rsa, canonical, "ABCD");

        await Assert.That(s_signature.Verify(signature, canonical, "ABCD")).IsTrue();
    }

    /// <summary>
    /// 验证算法不符返回假
    /// </summary>
    [Test]
    public async Task Verify_WrongAlgorithm_ReturnsFalse()
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("{}", IFurionPackageSignature.CurrentVersion);
        var signature = CloneWith(CreateSignature(rsa, canonical, null), algorithm: "RSA-SHA1");

        await Assert.That(s_signature.Verify(signature, canonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证指纹与公钥不匹配返回假
    /// </summary>
    [Test]
    public async Task Verify_FingerprintMismatch_ReturnsFalse()
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("{}", IFurionPackageSignature.CurrentVersion);
        var signature = CloneWith(CreateSignature(rsa, canonical, null), fingerprint: new string('0', 64));

        await Assert.That(s_signature.Verify(signature, canonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证公钥非 Base64 返回假
    /// </summary>
    [Test]
    public async Task Verify_InvalidPublicKeyBase64_ReturnsFalse()
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("{}", IFurionPackageSignature.CurrentVersion);
        var signature = CloneWith(CreateSignature(rsa, canonical, null), publicKey: "!!!");

        await Assert.That(s_signature.Verify(signature, canonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证公钥损坏返回假
    /// </summary>
    [Test]
    public async Task Verify_CorruptPublicKey_ReturnsFalse()
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("{}", IFurionPackageSignature.CurrentVersion);
        var signature = CloneWith(CreateSignature(rsa, canonical, null), publicKey: Convert.ToBase64String([1, 2, 3]), fingerprint: Convert.ToHexString(SHA256.HashData([1, 2, 3])));

        await Assert.That(s_signature.Verify(signature, canonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证签名值非 Base64 返回假
    /// </summary>
    [Test]
    public async Task Verify_InvalidSignatureBase64_ReturnsFalse()
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("{}", IFurionPackageSignature.CurrentVersion);
        var signature = CloneWith(CreateSignature(rsa, canonical, null), value: "!!!");

        await Assert.That(s_signature.Verify(signature, canonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证载荷被篡改返回假
    /// </summary>
    [Test]
    public async Task Verify_TamperedManifest_ReturnsFalse()
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("""{"id":"demo"}""", IFurionPackageSignature.CurrentVersion);
        var signature = CreateSignature(rsa, canonical, null);

        await Assert.That(s_signature.Verify(signature, s_signature.CreateCanonicalManifestJson("""{"id":"evil"}""", IFurionPackageSignature.CurrentVersion), null)).IsFalse();
    }

    /// <summary>
    /// 验证异钥验证返回假
    /// </summary>
    [Test]
    public async Task Verify_WrongKey_ReturnsFalse()
    {
        using var signer = RSA.Create(2048);
        using var other = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("{}", IFurionPackageSignature.CurrentVersion);
        var publicKey = other.ExportSubjectPublicKeyInfo();
        var signature = CloneWith(CreateSignature(signer, canonical, null), publicKey: Convert.ToBase64String(publicKey), fingerprint: Convert.ToHexString(SHA256.HashData(publicKey)));

        await Assert.That(s_signature.Verify(signature, canonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证空参数校验
    /// </summary>
    [Test]
    public async Task Verify_NullArguments_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => s_signature.Verify(null!, "{}", null)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("signature");
        var exception2 = (await Assert.That(() => s_signature.Verify(new FurionPluginSignature { Algorithm = "RSA-SHA256", Fingerprint = "f", Signer = "s", SignedAtUtc = DateTimeOffset.UtcNow, PublicKey = "k", Value = "v" }, null!, null)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("canonicalManifestJson");
    }

    /// <summary>
    /// 克隆并覆写作签名字段
    /// </summary>
    /// <param name="source">源签名</param>
    /// <param name="algorithm">新算法，默认空表示沿用</param>
    /// <param name="fingerprint">新指纹，默认空表示沿用</param>
    /// <param name="publicKey">新公钥，默认空表示沿用</param>
    /// <param name="value">新签名值，默认空表示沿用</param>
    /// <returns>新签名</returns>
    private static FurionPluginSignature CloneWith(FurionPluginSignature source, string? algorithm = null, string? fingerprint = null, string? publicKey = null, string? value = null) => new()
    {
        Algorithm = algorithm ?? source.Algorithm,
        Fingerprint = fingerprint ?? source.Fingerprint,
        Signer = source.Signer,
        SignedAtUtc = source.SignedAtUtc,
        PublicKey = publicKey ?? source.PublicKey,
        Value = value ?? source.Value
    };

    /// <summary>
    /// 创建插件签名
    /// </summary>
    /// <param name="rsa">RSA 私钥</param>
    /// <param name="canonical">规范化清单 JSON</param>
    /// <param name="entrySha256Hex">入口程序集摘要，空表示不参与签名</param>
    /// <returns>插件签名</returns>
    private static FurionPluginSignature CreateSignature(RSA rsa, string canonical, string? entrySha256Hex)
    {
        var payload = s_signature.CreateSignaturePayload(canonical, entrySha256Hex);
        var publicKey = rsa.ExportSubjectPublicKeyInfo();
        return new FurionPluginSignature
        {
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = Convert.ToHexString(SHA256.HashData(publicKey)),
            Signer = "monksoul <monksoul@furion.net>",
            SignedAtUtc = DateTimeOffset.UtcNow,
            PublicKey = Convert.ToBase64String(publicKey),
            Value = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        };
    }
}
