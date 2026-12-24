// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using Furion.Plugins.Manifest;
using FurionPack::Furion.Pack;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Furion.Tests;

/// <summary>
/// 签名覆盖契约一致性测试
/// </summary>
/// <remarks>
/// 清单每个字段都必须显式归入被签或不签之一。
/// </remarks>
public sealed class FurionPackageSignatureCoverageTests
{
    /// <summary>
    /// 验证清单字段全部归入被签或不签集合
    /// </summary>
    [Test]
    public async Task ManifestProperties_AreFullyClassified()
    {
        var contractNames = typeof(FurionPluginManifest)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static property => property.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(static property => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var signed = await ReadProperties("s_signedProperties");
        var unsigned = await ReadProperties("s_unsignedProperties");

        var classified = signed.Union(unsigned, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await Assert.That(contractNames.Except(classified, StringComparer.OrdinalIgnoreCase)).IsEmpty();
        await Assert.That(classified.Except(contractNames, StringComparer.OrdinalIgnoreCase)).IsEmpty();
        await Assert.That(signed.Intersect(unsigned, StringComparer.OrdinalIgnoreCase)).IsEmpty();
    }

    /// <summary>
    /// 验证端点接受域纳入签名面且改写后验签失败
    /// </summary>
    [Test]
    public async Task EndpointRealms_AreCoveredBySignature()
    {
        using var rsa = RSA.Create(2048);
        const string manifest = """{"id":"demo","name":"Demo","version":"1.0.0","entry":"Demo.dll","endpoints":[{"method":"GET","path":"/items","handler":"Demo:Items","permission":"items.read","realms":["self"]}]}""";
        var signer = new FurionPackageSigner();
        var signature = signer.Sign(manifest, null, rsa, "alice", DateTimeOffset.UnixEpoch);
        var protocol = new FurionPackageSignatureProtocol();
        var canonical = protocol.CreateCanonicalManifestJson(manifest, IFurionPackageSignature.CurrentVersion);
        var tampered = manifest.Replace("\"self\"", "\"*\"", StringComparison.Ordinal);
        var tamperedCanonical = protocol.CreateCanonicalManifestJson(tampered, IFurionPackageSignature.CurrentVersion);

        await Assert.That(protocol.Verify(signature, canonical, null)).IsTrue();
        await Assert.That(protocol.Verify(signature, tamperedCanonical, null)).IsFalse();
    }

    /// <summary>
    /// 验证签名展示字段不参与验签
    /// </summary>
    [Test]
    public async Task SignatureDisplayFields_AreNotPartOfVerification()
    {
        using var rsa = RSA.Create(2048);
        var signer = new FurionPackageSigner();
        var signature = signer.Sign("{}", null, rsa, "alice", DateTimeOffset.UnixEpoch);
        var relabeled = new FurionPluginSignature
        {
            Algorithm = signature.Algorithm,
            Fingerprint = signature.Fingerprint,
            Signer = "bob",
            SignedAtUtc = DateTimeOffset.MaxValue,
            PublicKey = signature.PublicKey,
            Value = signature.Value
        };

        var protocol = new FurionPackageSignatureProtocol();
        await Assert.That(protocol.Verify(relabeled, "{}", null)).IsTrue();
    }

    /// <summary>
    /// 读取签名协议内的字段名集合
    /// </summary>
    /// <param name="fieldName">字段名</param>
    /// <returns>字段名集合</returns>
    private static async Task<IReadOnlyCollection<string>> ReadProperties(string fieldName)
    {
        var field = typeof(FurionPackageSignatureProtocol).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static);
        await Assert.That(field).IsNotNull();
        return ((IEnumerable<string>)field!.GetValue(null)!).ToArray();
    }
}
