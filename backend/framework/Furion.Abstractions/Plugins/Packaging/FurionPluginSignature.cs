// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包作者签名
/// </summary>
/// <remarks>
/// 记录作者用私钥对清单、包内容摘要与入口程序集的签名。
/// 署名与签名时间是展示字段，不参与签名覆盖。
/// 信任判断看指纹、公钥与签名值。
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FurionPluginSignature
{
    /// <summary>
    /// 当前签名方案版本
    /// </summary>
    /// <remarks>
    /// 值为 4。
    /// 签名覆盖作者声明的字段、打包推导的宿主消费字段、包内容摘要与入口程序集摘要。
    /// </remarks>
    public static int CurrentVersion => 4;

    /// <summary>
    /// 签名方案版本
    /// </summary>
    /// <remarks>
    /// 默认取当前签名方案版本 <see cref="CurrentVersion" />。
    /// </remarks>
    public int Version { get; init; } = CurrentVersion;

    /// <summary>
    /// 签名算法
    /// </summary>
    /// <remarks>
    /// 当前只支持 RSA-SHA256。
    /// </remarks>
    public required string Algorithm { get; init; }

    /// <summary>
    /// 作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 作者公钥 DER 字节的 SHA-256 十六进制摘要，共 64 个字符。
    /// 指纹相同即同一作者。
    /// 赋值时归一化为大写十六进制，长度与格式由清单校验强制。
    /// </remarks>
    /// <exception cref="ArgumentException">指纹为空或只含空白时抛出</exception>
    public required string Fingerprint
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            field = value.ToUpperInvariant();
        }
    }

    /// <summary>
    /// 作者署名
    /// </summary>
    /// <remarks>
    /// 格式如 <c>"姓名 &lt;邮箱&gt;"</c>。
    /// </remarks>
    public required string Signer { get; init; }

    /// <summary>
    /// 签名时间
    /// </summary>
    /// <remarks>
    /// 必须是 UTC 时间，偏移为 Z。
    /// </remarks>
    public required DateTimeOffset SignedAtUtc { get; init; }

    /// <summary>
    /// 作者公钥
    /// </summary>
    /// <remarks>
    /// Base64 编码的作者公钥，格式为 DER X.509 SubjectPublicKeyInfo。
    /// </remarks>
    public required string PublicKey { get; init; }

    /// <summary>
    /// 签名值
    /// </summary>
    /// <remarks>
    /// Base64 编码的 RSA-SHA256 签名。
    /// </remarks>
    public required string Value { get; init; }
}
