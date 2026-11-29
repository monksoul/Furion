// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Pack;

/// <summary>
/// 插件包作者签名器
/// </summary>
/// <remarks>
/// 用作者 RSA 私钥给插件包清单签名。
/// 签名格式必须与运行时验签一致，否则包在安装期被拒。
/// </remarks>
internal sealed class FurionPackageSigner
{
    /// <summary>
    /// 不带 BOM 的 UTF-8 编码
    /// </summary>
    private static readonly UTF8Encoding s_utf8NoBom = new(false);

    /// <summary>
    /// 清单规范化与验签协议
    /// </summary>
    private readonly IFurionPackageSignature _protocol;

    /// <summary>
    /// 用内置协议初始化签名器
    /// </summary>
    public FurionPackageSigner() => _protocol = new FurionPackageSignatureProtocol();

    /// <summary>
    /// 用指定协议初始化签名器
    /// </summary>
    /// <param name="protocol">清单规范化与验签协议实现</param>
    internal FurionPackageSigner(IFurionPackageSignature protocol) => _protocol = protocol;

    /// <summary>
    /// 用作者私钥生成签名，方案版本取当前版本
    /// </summary>
    /// <param name="manifestJson">包内清单 JSON 文本，可带 <c>signature</c> 字段</param>
    /// <param name="entrySha256Hex">入口程序集 SHA-256 大写十六进制摘要，无入口时传空</param>
    /// <param name="authorPrivateKey">作者 RSA 私钥</param>
    /// <param name="signer">作者署名，写法如 <c>"姓名 &lt;邮箱&gt;"</c></param>
    /// <param name="signedAtUtc">签名时间</param>
    /// <returns>可直接写入清单的签名对象</returns>
    /// <exception cref="ArgumentNullException">清单、私钥或作者署名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">作者署名为空或只含空白时抛出</exception>
    /// <exception cref="CryptographicException">私钥材料不能签名时抛出</exception>
    /// <exception cref="JsonException">清单 JSON 非法时抛出</exception>
    public FurionPluginSignature Sign(string manifestJson, string? entrySha256Hex, RSA authorPrivateKey, string signer, DateTimeOffset signedAtUtc)
        => Sign(manifestJson, entrySha256Hex, authorPrivateKey, signer, signedAtUtc, IFurionPackageSignature.CurrentVersion);

    /// <summary>
    /// 用作者私钥生成签名，方案版本由参数指定
    /// </summary>
    /// <param name="manifestJson">包内清单 JSON 文本，可带 <c>signature</c> 字段</param>
    /// <param name="entrySha256Hex">入口程序集 SHA-256 大写十六进制摘要，无入口时传空</param>
    /// <param name="authorPrivateKey">作者 RSA 私钥</param>
    /// <param name="signer">作者署名，写法如 <c>"姓名 &lt;邮箱&gt;"</c></param>
    /// <param name="signedAtUtc">签名时间</param>
    /// <param name="signatureVersion">签名方案版本，必须等于当前版本</param>
    /// <returns>可直接写入清单的签名对象</returns>
    /// <exception cref="ArgumentNullException">清单、私钥或作者署名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">作者署名为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">签名方案版本不是当前版本时抛出</exception>
    /// <exception cref="CryptographicException">私钥材料不能签名时抛出</exception>
    /// <exception cref="JsonException">清单 JSON 非法时抛出</exception>
    public FurionPluginSignature Sign(string manifestJson, string? entrySha256Hex, RSA authorPrivateKey, string signer, DateTimeOffset signedAtUtc, int signatureVersion)
    {
        ArgumentNullException.ThrowIfNull(manifestJson);
        ArgumentNullException.ThrowIfNull(authorPrivateKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(signer);
        if (signatureVersion != IFurionPackageSignature.CurrentVersion)
        {
            throw new ArgumentOutOfRangeException(nameof(signatureVersion), signatureVersion, $"Only signature scheme version {IFurionPackageSignature.CurrentVersion} is supported.");
        }

        var canonical = _protocol.CreateCanonicalManifestJson(manifestJson, signatureVersion);
        var payload = s_utf8NoBom.GetBytes(_protocol.CreateSignaturePayload(canonical, entrySha256Hex));
        var signatureBytes = authorPrivateKey.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var publicKeyDer = authorPrivateKey.ExportSubjectPublicKeyInfo();

        return new FurionPluginSignature
        {
            Version = signatureVersion,
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = Convert.ToHexString(SHA256.HashData(publicKeyDer)),
            Signer = signer,
            SignedAtUtc = signedAtUtc,
            PublicKey = Convert.ToBase64String(publicKeyDer),
            Value = Convert.ToBase64String(signatureBytes)
        };
    }

    /// <summary>
    /// 计算入口程序集 SHA-256 摘要
    /// </summary>
    /// <param name="entryStream">入口程序集流</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>大写十六进制摘要</returns>
    /// <exception cref="ArgumentNullException">入口程序集流为空时抛出</exception>
    public Task<string> ComputeEntrySha256HexAsync(Stream entryStream, CancellationToken cancellationToken = default) =>
        _protocol.ComputeEntrySha256HexAsync(entryStream, cancellationToken);
}
