// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包作者签名协议的内置实现
/// </summary>
/// <remarks>
/// 作者私钥签名由 Furion.Pack 的签名器执行。
/// </remarks>
internal sealed class FurionPackageSignatureProtocol : IFurionPackageSignature
{
    /// <summary>
    /// 签名属性名
    /// </summary>
    private const string SignaturePropertyName = "signature";

    /// <summary>
    /// 载荷分隔符
    /// </summary>
    private const string PayloadSeparator = "\n";

    /// <summary>
    /// 包内容摘要属性名
    /// </summary>
    /// <remarks>
    /// 当前签名方案的签名面必须包含这个属性。
    /// </remarks>
    private const string PackageDigestPropertyName = "packageSha256";

    /// <summary>
    /// 参与签名的字段名集合
    /// </summary>
    /// <remarks>
    /// 包内容摘要必须纳入签名。
    /// 契约新增字段必须显式归入被签或不签之一，否则一致性测试失败。
    /// </remarks>
    private static readonly FrozenSet<string> s_signedProperties = FrozenSet.ToFrozenSet(
    [
        "id", "name", "version", "description", "author", "company", "contact", "license", "repository", "homepage", "icon",
        "dependencies", "entry", "shape", "system", "endpoints", "frontend", "home", "mountAt", "licensing", "sharedContracts", "hostAssemblies", "process",
        PackageDigestPropertyName, "targetFurionVersion", "nugetPackages", "targetFrameworks", "administrationContracts", "tags"
    ], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 不参与签名的清单字段名集合
    /// </summary>
    /// <remarks>
    /// 签名本身与自由扩展字段都不参与签名。
    /// 契约新增字段必须显式归入被签或不签之一，否则一致性测试失败。
    /// </remarks>
    private static readonly FrozenSet<string> s_unsignedProperties = FrozenSet.ToFrozenSet(
    [
        "signature", "extensions", "$schema"
    ], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 无字节顺序标记的 UTF-8 编码器
    /// </summary>
    private static readonly UTF8Encoding s_utf8NoBom = new(false);

    /// <inheritdoc />
    public string CreateCanonicalManifestJson(string manifestJson, int signatureVersion)
    {
        ArgumentNullException.ThrowIfNull(manifestJson);
        if (signatureVersion != IFurionPackageSignature.CurrentVersion)
        {
            throw new ArgumentOutOfRangeException(nameof(signatureVersion), signatureVersion,
                $"Only signature scheme version {IFurionPackageSignature.CurrentVersion} is supported.");
        }

        using var document = JsonDocument.Parse(TrimByteOrderMark(manifestJson),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return Canonicalize(document.RootElement, root: true);
    }

    /// <inheritdoc />
    public byte[] CreateCanonicalManifestJsonBytes(string manifestJson, int signatureVersion) =>
        s_utf8NoBom.GetBytes(CreateCanonicalManifestJson(manifestJson, signatureVersion));

    /// <inheritdoc />
    public string CreateSignaturePayload(string canonicalManifestJson, string? entrySha256Hex)
    {
        ArgumentNullException.ThrowIfNull(canonicalManifestJson);
        return entrySha256Hex is null
            ? canonicalManifestJson
            : canonicalManifestJson + PayloadSeparator + entrySha256Hex;
    }

    /// <inheritdoc />
    public async Task<string> ComputeEntrySha256HexAsync(Stream entryStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entryStream);
        return Convert.ToHexString(await SHA256.HashDataAsync(entryStream, cancellationToken));
    }

    /// <inheritdoc />
    public bool Verify(FurionPluginSignature signature, string canonicalManifestJson, string? entrySha256Hex)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(canonicalManifestJson);
        if (signature.Version != IFurionPackageSignature.CurrentVersion)
        {
            return false;
        }

        if (!string.Equals(signature.Algorithm, IFurionPackageSignature.AlgorithmName, StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(signature.Fingerprint)
            || string.IsNullOrWhiteSpace(signature.PublicKey)
            || string.IsNullOrWhiteSpace(signature.Value))
        {
            return false;
        }

        try
        {
            var publicKeyDer = Convert.FromBase64String(signature.PublicKey);
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(publicKeyDer)), signature.Fingerprint,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(publicKeyDer, out _);
            var payload = s_utf8NoBom.GetBytes(CreateSignaturePayload(canonicalManifestJson, entrySha256Hex));
            return rsa.VerifyData(payload, Convert.FromBase64String(signature.Value), HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// 去掉文本开头的字节顺序标记
    /// </summary>
    /// <remarks>
    /// 有无标记的 JSON 签名结果一致。
    /// </remarks>
    /// <param name="json">清单 JSON 文本</param>
    /// <returns>不带字节顺序标记的文本</returns>
    internal static string TrimByteOrderMark(string json) => json.Length > 0 && json[0] == '﻿' ? json[1..] : json;

    /// <summary>
    /// 规范化 JSON 节点
    /// </summary>
    /// <remarks>
    /// 对象剔除签名属性并按属性名排序。
    /// 数组保持顺序，字符串按 JSON 默认规则转义。
    /// </remarks>
    /// <param name="element">JSON 节点</param>
    /// <param name="root">是否根对象，只有根对象按签名面裁剪字段</param>
    /// <returns>规范化后的文本</returns>
    private static string Canonicalize(JsonElement element, bool root)
    {
        if (element.ValueKind is JsonValueKind.Object)
        {
            var properties = element.EnumerateObject()
                .Where(property => !property.Name.Equals(SignaturePropertyName, StringComparison.OrdinalIgnoreCase)
                                   && (!root || s_signedProperties.Contains(property.Name)));
            var ordered = properties.OrderBy(static property => property.Name, StringComparer.Ordinal);
            return "{" + string.Join(",",
                ordered.Select(static property =>
                    JsonSerializer.Serialize(property.Name) + ":" + Canonicalize(property.Value, root: false))) + "}";
        }

        if (element.ValueKind is JsonValueKind.Array)
        {
            return "[" + string.Join(",",
                element.EnumerateArray().Select(static item => Canonicalize(item, root: false))) + "]";
        }

        return element.ValueKind is JsonValueKind.String
            ? JsonSerializer.Serialize(element.GetString())
            : element.GetRawText();
    }
}
