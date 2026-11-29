// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Pack;

/// <summary>
/// 打包选项
/// </summary>
internal sealed class FurionPackOptions
{
    /// <summary>
    /// 待打包内容根目录
    /// </summary>
    /// <remarks>
    /// 根目录必须含一个 <c>furion-plugin.json</c>，其余文件按相对路径打进包内。
    /// </remarks>
    public required string SourceDirectory { get; init; }

    /// <summary>
    /// 输出的 .fpkg 文件路径
    /// </summary>
    public required string OutputPath { get; init; }

    /// <summary>
    /// 作者 RSA 私钥
    /// </summary>
    /// <remarks>
    /// 与 <see cref="AuthorKeyPath" />、<see cref="AuthorPrivateKeyPem" /> 三选一，都为空时产出不签名包。
    /// </remarks>
    public RSA? AuthorPrivateKey { get; init; }

    /// <summary>
    /// 作者私钥 PEM 文本
    /// </summary>
    /// <remarks>
    /// 命令行经 <c>FURION_SIGNING_KEY</c> 环境变量传入，与 <see cref="AuthorPrivateKey" />、<see cref="AuthorKeyPath" /> 三选一。
    /// 禁止由命令行参数直传。
    /// </remarks>
    public string? AuthorPrivateKeyPem { get; init; }

    /// <summary>
    /// 作者私钥 PEM 文件路径
    /// </summary>
    /// <remarks>
    /// 支持 PKCS#8 与 PKCS#1 私钥 PEM，设置后必须提供 <see cref="Signer" />。
    /// </remarks>
    public string? AuthorKeyPath { get; init; }

    /// <summary>
    /// 作者署名
    /// </summary>
    /// <remarks>
    /// 格式如 <c>"姓名 &lt;邮箱&gt;"</c>，仅签名时必填。
    /// </remarks>
    public string? Signer { get; init; }

    /// <summary>
    /// 签名方案版本
    /// </summary>
    /// <remarks>
    /// 默认 <see cref="IFurionPackageSignature.CurrentVersion" />，仅签名时生效。
    /// </remarks>
    public int SignatureVersion { get; init; } = IFurionPackageSignature.CurrentVersion;

    /// <summary>
    /// 签名时间
    /// </summary>
    /// <remarks>
    /// 为空时取环境变量 <c>SOURCE_DATE_EPOCH</c> 的 Unix 秒值，仍未设置时取当前 UTC 时间。
    /// 固定这个值后同一输入产出字节一致的签名包。
    /// </remarks>
    public DateTimeOffset? SignedAtUtc { get; init; }

    /// <summary>
    /// 是否随包携带 PDB 符号文件
    /// </summary>
    /// <remarks>
    /// 默认携带。
    /// 宿主与契约程序集的符号随程序集一并剔除。
    /// </remarks>
    public bool IncludeSymbols { get; init; } = true;

    /// <summary>
    /// 是否随包携带 XML 文档文件
    /// </summary>
    /// <remarks>
    /// 默认不携带。
    /// </remarks>
    public bool IncludeXmlDocs { get; init; }

    /// <summary>
    /// 是否允许覆盖已签名产物
    /// </summary>
    /// <remarks>
    /// 默认只允许同一作者密钥覆盖已签名产物。
    /// 未签名或不同作者密钥的新包必须打开本开关才能替换已签名文件。
    /// </remarks>
    public bool AllowResign { get; init; }
}
