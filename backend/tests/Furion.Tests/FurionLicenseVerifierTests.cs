// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件商业许可验证器的测试
/// </summary>
/// <remarks>
/// 许可由 RSA 私钥签名，验签只用公钥。
/// 插件标识、版本、宿主指纹与过期时间任一项不符即判无效。
/// 拒绝时都抛出错误码 <c>plugin.license_invalid</c>。
/// </remarks>
public sealed class FurionLicenseVerifierTests
{
    /// <summary>
    /// 验证宿主指纹稳定且非明文
    /// </summary>
    [Test]
    public async Task ComputeHostFingerprint_StableAndObfuscated()
    {
        var first = TestHelpers.HostFingerprint();
        var second = TestHelpers.HostFingerprint();

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).Length().IsEqualTo(64);
        await Assert.That(first).DoesNotContain(Environment.MachineName);
    }

    /// <summary>
    /// 验证合法许可通过
    /// </summary>
    [Test]
    public async Task Verify_ValidLicense_Passes()
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        var signer = SignWith(rsa);
        var document = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer);

        await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", document, publicKey)).ThrowsNothing();
    }

    /// <summary>
    /// 验证信任根缺失与格式非法拒绝
    /// </summary>
    [Test]
    public async Task Verify_MissingTrustRootOrMalformed_ThrowsLicenseInvalid()
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        var signer = SignWith(rsa);
        var envelope = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer);

        var missingKey = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", envelope, null)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(missingKey.Code).IsEqualTo("plugin.license_invalid");
        var blankKey = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", envelope, " ")).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(blankKey.Code).IsEqualTo("plugin.license_invalid");
        var malformed = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", "not json", publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(malformed.Code).IsEqualTo("plugin.license_invalid");
        var empty = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", "{}", publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(empty.Code).IsEqualTo("plugin.license_invalid");
        var nullDocument = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", "null", publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(nullDocument.Code).IsEqualTo("plugin.license_invalid");
    }

    /// <summary>
    /// 验证插件、版本与宿主失配拒绝
    /// </summary>
    [Test]
    public async Task Verify_IdentityMismatch_ThrowsLicenseInvalid()
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        var signer = SignWith(rsa);
        var envelope = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer);

        var exception = (await Assert.That(() => new FurionLicenseVerifier().Verify("other", "1.0.0", envelope, publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.license_invalid");
        var exception2 = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "2.0.0", envelope, publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception2.Code).IsEqualTo("plugin.license_invalid");
        var wrongFingerprint = BuildEnvelope("paid", "1.0.0", "another-host-fingerprint", signer);
        var exception3 = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", wrongFingerprint, publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception3.Code).IsEqualTo("plugin.license_invalid");
    }

    /// <summary>
    /// 验证过期、畸形过期与签名篡改拒绝
    /// </summary>
    [Test]
    public async Task Verify_ExpiredOrTampered_ThrowsLicenseInvalid()
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        var signer = SignWith(rsa);
        var expired = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer, "2000-01-01T00:00:00Z");
        var exception = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", expired, publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.license_invalid");
        var malformedExpiry = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer, "not-a-date");
        var exception2 = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", malformedExpiry, publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception2.Code).IsEqualTo("plugin.license_invalid");

        var tampered = JsonSerializer.Deserialize<FurionLicenseVerifier.FurionLicenseEnvelope>(BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer))! with { Signature = Convert.ToBase64String(new byte[64]) };
        var exception3 = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", JsonSerializer.Serialize(tampered), publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception3.Code).IsEqualTo("plugin.license_invalid");
        var badSignature = JsonSerializer.Deserialize<FurionLicenseVerifier.FurionLicenseEnvelope>(BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer))! with { Signature = "!!!" };
        var exception4 = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", JsonSerializer.Serialize(badSignature), publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception4.Code).IsEqualTo("plugin.license_invalid");
        var badKey = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer);
        var exception5 = (await Assert.That(() => new FurionLicenseVerifier().Verify("paid", "1.0.0", badKey, "not a pem")).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception5.Code).IsEqualTo("plugin.license_invalid");
    }

    /// <summary>
    /// 验证固定时钟下过期边界判定
    /// </summary>
    [Test]
    public async Task Verify_FixedClock_ExpiryBoundary()
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        var signer = SignWith(rsa);
        var boundary = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var atExpiry = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer, "2000-01-01T00:00:00Z");
        var exception = (await Assert.That(() => new FurionLicenseVerifier(new FixedTimeProvider(boundary)).Verify("paid", "1.0.0", atExpiry, publicKey)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.license_invalid");
        var beforeExpiry = BuildEnvelope("paid", "1.0.0", TestHelpers.HostFingerprint(), signer, "2000-01-02T00:00:00Z");
        new FurionLicenseVerifier(new FixedTimeProvider(boundary)).Verify("paid", "1.0.0", beforeExpiry, publicKey);
    }

    /// <summary>
    /// 验证许可文件路径与清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetLicensePathAndRemove(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DataDirectory = "furion-data"
            }
        };

        var path = FurionLicenseVerifier.GetLicensePath(options, environment, "paid");
        await Assert.That(path).EndsWith(Path.Combine("furion-data", "licenses", "paid.furion"));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "envelope", cancellationToken);
        FurionLicenseVerifier.Remove(options, environment, "paid");
        await Assert.That(File.Exists(path)).IsFalse();
        FurionLicenseVerifier.Remove(options, environment, "paid");
    }

    /// <summary>
    /// 构建 RSA 签名委托
    /// </summary>
    /// <param name="rsa">私钥</param>
    /// <returns>签名委托</returns>
    private static Func<byte[], string> SignWith(RSA rsa) => payload => Convert.ToBase64String(rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

    /// <summary>
    /// 构建许可信封
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本</param>
    /// <param name="fingerprint">宿主指纹</param>
    /// <param name="signer">签名委托</param>
    /// <param name="expiresAtUtc">过期时间，默认空表示不过期</param>
    /// <returns>许可信封 JSON</returns>
    private static string BuildEnvelope(string pluginId, string version, string fingerprint, Func<byte[], string> signer, string? expiresAtUtc = null)
    {
        var issuedAtUtc = "2000-01-01T00:00:00Z";
        var payload = pluginId + "\n" + version + "\n" + fingerprint + "\n" + issuedAtUtc + "\n" + expiresAtUtc;
        var envelope = new FurionLicenseVerifier.FurionLicenseEnvelope(pluginId, version, fingerprint, issuedAtUtc, expiresAtUtc, signer(Encoding.UTF8.GetBytes(payload)));
        return JsonSerializer.Serialize(envelope);
    }

    /// <summary>
    /// 许可证验证测试用的固定时钟
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="TimeProvider" />，<see cref="TimeProvider.GetUtcNow" /> 永远返回构造传入的固定时间。
    /// </remarks>
    /// <param name="utcNow">固定当前时间</param>
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
