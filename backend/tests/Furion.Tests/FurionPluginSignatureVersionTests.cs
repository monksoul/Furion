// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 签名方案版本与规范化规则测试
/// </summary>
/// <remarks>
/// 规范化指把清单整理成固定字节串后再签名。
/// 覆盖版本化规范化、生成字段不入签名面与字段增删的验签结果。
/// </remarks>
public sealed class FurionPluginSignatureVersionTests
{
    /// <summary>
    /// 签名协议替身
    /// </summary>
    private static readonly FurionPackageSignatureProtocol s_signature = new();

    /// <summary>
    /// 验证当前签名方案版本为 4
    /// </summary>
    [Test]
    public async Task CurrentVersion_IsFour() => await Assert.That(IFurionPackageSignature.CurrentVersion).IsEqualTo(4);

    /// <summary>
    /// 验证当前版本保留打包生成字段
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_CurrentVersion_KeepsGeneratedFields()
    {
        var json = """{"id":"demo","name":"演示","version":"1.0.0","targetFurionVersion":"6","nugetPackages":{"A":"1.0.0"},"targetFrameworks":["net11.0"],"futureField":true}""";

        var canonical = s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion);

        await Assert.That(canonical).IsEqualTo("""{"id":"demo","name":"\u6F14\u793A","nugetPackages":{"A":"1.0.0"},"targetFrameworks":["net11.0"],"targetFurionVersion":"6","version":"1.0.0"}""");
    }

    /// <summary>
    /// 验证当前版本把包摘要纳入作者签名面
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_CurrentVersion_KeepsPackageDigest()
    {
        var json = """{"id":"demo","name":"demo","version":"1.0.0","packageSha256":"AABB"}""";

        var canonical = s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion);

        await Assert.That(canonical).Contains("\"packageSha256\":\"AABB\"");
    }

    /// <summary>
    /// 验证旧签名方案版本被拒绝，不能生成规范化清单
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_LegacyVersion_Throws()
    {
        var json = """{"id":"demo","name":"demo","version":"1.0.0","packageSha256":"AABB"}""";

        await Assert.That(() => s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion - 1)).ThrowsExactly<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// 验证旧签名方案版本的签名一律验签失败
    /// </summary>
    [Test]
    public async Task Verify_LegacyVersion_ReturnsFalse()
    {
        var signature = new FurionPluginSignature
        {
            Version = IFurionPackageSignature.CurrentVersion - 1,
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = new string('A', 64),
            Signer = "a <a@example.com>",
            SignedAtUtc = DateTimeOffset.UnixEpoch,
            PublicKey = "AA==",
            Value = "AA=="
        };

        await Assert.That(s_signature.Verify(signature, """{"id":"demo"}""", null)).IsFalse();
    }

    /// <summary>
    /// 验证签名对象缺省使用当前方案版本
    /// </summary>
    [Test]
    public async Task Signature_DefaultVersion_IsCurrentVersion()
        => await Assert.That(new FurionPluginSignature
        {
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = new string('A', 64),
            Signer = "a <a@example.com>",
            SignedAtUtc = DateTimeOffset.UnixEpoch,
            PublicKey = "AA==",
            Value = "AA==",
        }.Version).IsEqualTo(IFurionPackageSignature.CurrentVersion);

    /// <summary>
    /// 验证当前版本不裁剪嵌套对象字段
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_CurrentVersion_KeepsNestedFields()
    {
        var json = """{"endpoints":[{"method":"GET","path":"/x","text":"t"}],"frontend":{"path":"wwwroot","entry":"index.html"},"id":"demo","name":"演示","version":"1.0.0"}""";

        var canonical = s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion);

        await Assert.That(canonical).IsEqualTo("""{"endpoints":[{"method":"GET","path":"/x","text":"t"}],"frontend":{"entry":"index.html","path":"wwwroot"},"id":"demo","name":"\u6F14\u793A","version":"1.0.0"}""");
    }

    /// <summary>
    /// 验证当前版本仍剔除任意层级的签名属性
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_CurrentVersion_DropsSignatureEverywhere()
    {
        var json = """{"frontend":{"path":"wwwroot","entry":"index.html","signature":"y"},"id":"demo","name":"演示","version":"1.0.0","signature":{"value":"x"}}""";

        var canonical = s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion);

        await Assert.That(canonical).IsEqualTo("""{"frontend":{"entry":"index.html","path":"wwwroot"},"id":"demo","name":"\u6F14\u793A","version":"1.0.0"}""");
    }

    /// <summary>
    /// 验证字节顺序标记不改变规范化结果
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_ByteOrderMark_IsStripped()
    {
        var json = """{"id":"demo","name":"演示","version":"1.0.0"}""";

        await Assert.That(s_signature.CreateCanonicalManifestJson("\uFEFF" + json, IFurionPackageSignature.CurrentVersion)).IsEqualTo(s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion));
    }

    /// <summary>
    /// 验证空文本抛出 JSON 异常
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_EmptyText_ThrowsJsonException() => await Assert.That(() => s_signature.CreateCanonicalManifestJson(string.Empty, IFurionPackageSignature.CurrentVersion)).Throws<JsonException>();

    /// <summary>
    /// 验证空引用抛出参数空异常
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_Null_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => s_signature.CreateCanonicalManifestJson(null!, IFurionPackageSignature.CurrentVersion)).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("manifestJson");
    }

    /// <summary>
    /// 验证非法方案版本被拒绝
    /// </summary>
    [Test]
    public async Task CreateCanonicalManifestJson_InvalidVersion_ThrowsArgumentOutOfRangeException()
    {
        var exception = (await Assert.That(() => s_signature.CreateCanonicalManifestJson("{}", 0)).ThrowsExactly<ArgumentOutOfRangeException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("signatureVersion");
    }

    /// <summary>
    /// 验证规范化字节为无 BOM 的 UTF-8
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateCanonicalManifestJsonBytes_AreBomlessUtf8(CancellationToken cancellationToken)
    {
        var json = """{"name":"演示","id":"demo","version":"1.0.0"}""";

        var bytes = s_signature.CreateCanonicalManifestJsonBytes(json, IFurionPackageSignature.CurrentVersion);

        await Assert.That(bytes).IsEquivalentTo(Encoding.UTF8.GetBytes(s_signature.CreateCanonicalManifestJson(json, IFurionPackageSignature.CurrentVersion)), CollectionOrdering.Matching);
        await Assert.That(bytes[0]).IsNotEqualTo(0xEF);
        await Assert.That(Encoding.UTF8.GetString(bytes)).StartsWith("{\"id\"");
    }

    /// <summary>
    /// 验证未知方案版本一律拒绝
    /// </summary>
    /// <param name="version">版本号</param>
    [Test]
    [Arguments(0)]
    [Arguments(2)]
    [Arguments(5)]
    public async Task Verify_UnknownVersion_ReturnsFalse(int version)
    {
        using var rsa = RSA.Create(2048);
        var canonical = s_signature.CreateCanonicalManifestJson("""{"id":"demo","name":"demo","version":"1.0.0"}""", IFurionPackageSignature.CurrentVersion);

        await Assert.That(s_signature.Verify(Clone(CreateSignature(rsa, canonical, null), version: version), canonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证当前版本下打包生成字段被篡改即验签失败
    /// </summary>
    [Test]
    public async Task Verify_CurrentVersion_FailsOnGeneratedFieldChanges()
    {
        using var rsa = RSA.Create(2048);
        var authorJson = """{"id":"demo","name":"演示","version":"1.0.0","entry":"Demo.dll"}""";
        var signature = Clone(CreateSignature(rsa, s_signature.CreateCanonicalManifestJson(authorJson, IFurionPackageSignature.CurrentVersion), null), IFurionPackageSignature.CurrentVersion);
        var packagedJson = """{"id":"demo","name":"演示","version":"1.0.0","entry":"Demo.dll","targetFurionVersion":"6","targetFrameworks":["net11.0"],"nugetPackages":{"A":"1.0.0"}}""";

        await Assert.That(s_signature.Verify(signature, s_signature.CreateCanonicalManifestJson(packagedJson, signature.Version), null)).IsFalse();
    }

    /// <summary>
    /// 验证当前版本下作者字段被篡改即验签失败
    /// </summary>
    [Test]
    public async Task Verify_CurrentVersion_FailsOnAuthorFieldChanges()
    {
        using var rsa = RSA.Create(2048);
        var authorJson = """{"id":"demo","name":"演示","version":"1.0.0"}""";
        var signature = Clone(CreateSignature(rsa, s_signature.CreateCanonicalManifestJson(authorJson, IFurionPackageSignature.CurrentVersion), null), IFurionPackageSignature.CurrentVersion);
        var tamperedJson = """{"id":"demo","name":"篡改","version":"1.0.0","targetFurionVersion":"6"}""";

        await Assert.That(s_signature.Verify(signature, s_signature.CreateCanonicalManifestJson(tamperedJson, IFurionPackageSignature.CurrentVersion), null)).IsFalse();
    }

    /// <summary>
    /// 验证缺省签名版本按当前方案版本解析
    /// </summary>
    [Test]
    public async Task Parse_SignatureWithoutVersion_DefaultsToCurrentVersion()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "demo.dll",
              "packageSha256": "00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF",
              "signature": { "algorithm": "RSA-SHA256", "fingerprint": "00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF", "signer": "s", "signedAtUtc": "2026-01-01T00:00:00+00:00", "publicKey": "QUJD", "value": "QUJD" }
            }
            """);

        await Assert.That(manifest.Signature).IsNotNull();
        await Assert.That(manifest.Signature!.Version).IsEqualTo(IFurionPackageSignature.CurrentVersion);
    }

    /// <summary>
    /// 验证打包生成字段进入清单哈希口径
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Integrity_CoversGeneratedFields(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "demo.dll", TargetFurionVersion = "6", NuGetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" }, TargetFrameworks = ["net11.0"] };

        var chain = await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(manifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;
        var environment = new TestHelpers.FakeEnvironment(testContext.TempDirectory);
        var table = FurionPackageIntegrity.Load(testContext.Options, environment, record.PluginId)!;

        await Assert.That(FurionPackageIntegrity.Verify(record.InstallPath, record.Entry, table, out var mismatch)).IsTrue();
        var manifestPath = Path.Combine(record.InstallPath, "furion-plugin.json");
        var original = File.ReadAllText(manifestPath);
        var tampered = original.Replace("\"targetFurionVersion\":\"6\"", "\"targetFurionVersion\":\"7\"", StringComparison.Ordinal);
        await Assert.That(tampered).IsNotEqualTo(original);
        File.WriteAllText(manifestPath, tampered);

        await Assert.That(FurionPackageIntegrity.Verify(record.InstallPath, record.Entry, table, out var tamperedMismatch)).IsFalse();
        await Assert.That(tamperedMismatch).IsEqualTo("furion-plugin.json");
    }

    /// <summary>
    /// 验证当前版本签名包在安装期通过验签
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_CurrentSignatureWithGeneratedFields_Accepted(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var packageSha256 = await TestHelpers.PackageDigestAsync(("demo.dll", "stub"));
        var authorJson = $$"""{"id":"demo","name":"演示","version":"1.0.0","entry":"demo.dll","targetFurionVersion":"6","targetFrameworks":["net11.0"],"nugetPackages":{"A":"1.0.0"},"packageSha256":"{{packageSha256}}"}""";
        var entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stub")));
        var signature = Clone(CreateSignature(rsa, s_signature.CreateCanonicalManifestJson(authorJson, IFurionPackageSignature.CurrentVersion), entrySha256), IFurionPackageSignature.CurrentVersion);
        var packagedJson = JsonSerializer.Serialize(new { id = "demo", name = "演示", version = "1.0.0", entry = "demo.dll", targetFurionVersion = "6", targetFrameworks = new[] { "net11.0" }, nugetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" }, packageSha256, signature });
        using var testContext = new RegistryTestContext();

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", packagedJson), ("demo.dll", "stub")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.Signed).IsTrue();
        await Assert.That(record.Manifest.TargetFurionVersion).IsEqualTo("6");
    }

    /// <summary>
    /// 验证安装期拒绝被篡改的推导字段，签名不再只保护作者字段
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_TamperedDerivedField_Rejected(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var packageSha256 = await TestHelpers.PackageDigestAsync(("demo.dll", "stub"));
        var authorJson = $$"""{"id":"demo","name":"演示","version":"1.0.0","entry":"demo.dll","targetFurionVersion":"6","targetFrameworks":["net11.0"],"nugetPackages":{"A":"1.0.0"},"packageSha256":"{{packageSha256}}"}""";
        var entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stub")));
        var signature = Clone(CreateSignature(rsa, s_signature.CreateCanonicalManifestJson(authorJson, IFurionPackageSignature.CurrentVersion), entrySha256), IFurionPackageSignature.CurrentVersion);
        var packagedJson = JsonSerializer.Serialize(new { id = "demo", name = "演示", version = "1.0.0", entry = "demo.dll", targetFurionVersion = "7", targetFrameworks = new[] { "net11.0" }, nugetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" }, packageSha256, signature });
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", packagedJson), ("demo.dll", "stub")), null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
    }

    /// <summary>
    /// 验证当前版本签名包被篡改作者字段后安装期拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_CurrentSignatureTampered_Rejected(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var packageSha256 = await TestHelpers.PackageDigestAsync(("demo.dll", "stub"));
        var authorJson = $$"""{"id":"demo","name":"演示","version":"1.0.0","entry":"demo.dll","targetFurionVersion":"6","packageSha256":"{{packageSha256}}"}""";
        var entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stub")));
        var signature = Clone(CreateSignature(rsa, s_signature.CreateCanonicalManifestJson(authorJson, IFurionPackageSignature.CurrentVersion), entrySha256), IFurionPackageSignature.CurrentVersion);
        var packagedJson = JsonSerializer.Serialize(new { id = "demo", name = "篡改", version = "1.0.0", entry = "demo.dll", targetFurionVersion = "6", packageSha256, signature });
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", packagedJson), ("demo.dll", "stub")), null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
    }

    /// <summary>
    /// 创建作者签名
    /// </summary>
    /// <param name="rsa">作者密钥</param>
    /// <param name="canonicalManifestJson">规范化清单</param>
    /// <param name="entrySha256Hex">入口程序集摘要</param>
    /// <returns>作者签名</returns>
    private static FurionPluginSignature CreateSignature(RSA rsa, string canonicalManifestJson, string? entrySha256Hex)
    {
        var publicKey = rsa.ExportSubjectPublicKeyInfo();
        var payload = Encoding.UTF8.GetBytes(s_signature.CreateSignaturePayload(canonicalManifestJson, entrySha256Hex));
        return new FurionPluginSignature
        {
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = Convert.ToHexString(SHA256.HashData(publicKey)),
            Signer = "tester",
            SignedAtUtc = DateTimeOffset.UnixEpoch,
            PublicKey = Convert.ToBase64String(publicKey),
            Value = Convert.ToBase64String(rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        };
    }

    /// <summary>
    /// 克隆签名并覆写方案版本
    /// </summary>
    /// <param name="source">源签名</param>
    /// <param name="version">方案版本</param>
    /// <returns>新签名</returns>
    private static FurionPluginSignature Clone(FurionPluginSignature source, int version) => new()
    {
        Version = version,
        Algorithm = source.Algorithm,
        Fingerprint = source.Fingerprint,
        Signer = source.Signer,
        SignedAtUtc = source.SignedAtUtc,
        PublicKey = source.PublicKey,
        Value = source.Value
    };
}
