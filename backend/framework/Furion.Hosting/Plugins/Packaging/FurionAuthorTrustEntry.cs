// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Packaging;

/// <summary>
/// 受信作者公钥指纹条目
/// </summary>
/// <remarks>
/// 指纹是作者公钥 SPKI DER 字节的 SHA-256 摘要，与清单签名里的指纹同算法。
/// 指纹为 64 个字符的十六进制，输入不区分大小写，保存时归一化为大写。
/// 静态配置来源的条目不能被管理面删除。
/// </remarks>
public sealed record FurionAuthorTrustEntry
{
    /// <summary>
    /// 静态配置受信来源
    /// </summary>
    public const string ConfigSource = "config";

    /// <summary>
    /// 运行时批准受信来源
    /// </summary>
    public const string AdminSource = "admin";

    /// <summary>
    /// 初始化受信作者公钥指纹条目
    /// </summary>
    /// <param name="fingerprint">作者公钥指纹，64 个字符的十六进制，大小写不敏感</param>
    /// <param name="label">管理员可读标签，可为空</param>
    /// <param name="addedAtUtc">条目加入受信库的时间</param>
    /// <param name="source">条目来源，静态配置或运行时批准</param>
    /// <exception cref="ArgumentException">指纹格式或来源取值不合法时抛出</exception>
    public FurionAuthorTrustEntry(string fingerprint, string? label, DateTimeOffset addedAtUtc, string source)
    {
        Fingerprint = fingerprint;
        Label = label;
        AddedAtUtc = addedAtUtc;
        Source = source;
    }

    /// <summary>
    /// 作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 64 个字符的大写十六进制。
    /// 赋入小写时自动归一化为大写。
    /// </remarks>
    /// <exception cref="ArgumentException">不是 64 个十六进制字符时抛出</exception>
    public string Fingerprint
    {
        get;
        init
        {
            if (value is null || value.Length != 64 || !value.All(Uri.IsHexDigit))
            {
                throw new ArgumentException("The fingerprint must be a 64-character hexadecimal SHA-256 digest.", nameof(value));
            }

            field = value.ToUpperInvariant();
        }
    } = string.Empty;

    /// <summary>
    /// 管理员可读标签
    /// </summary>
    /// <remarks>
    /// 没有标签时为空。
    /// </remarks>
    public string? Label { get; init; }

    /// <summary>
    /// 条目加入受信库的时间
    /// </summary>
    public DateTimeOffset AddedAtUtc { get; init; }

    /// <summary>
    /// 批准人
    /// </summary>
    /// <remarks>
    /// 运行时批准时记录操作人标识，静态配置受信时为空。
    /// </remarks>
    public string? ApprovedBy { get; init; }

    /// <summary>
    /// 条目来源
    /// </summary>
    /// <remarks>
    /// 静态配置受信或运行时批准持久化。
    /// 默认为静态配置受信。
    /// </remarks>
    /// <exception cref="ArgumentException">不是静态配置或运行时批准时抛出</exception>
    public string Source
    {
        get;
        init
        {
            if (value is not (ConfigSource or AdminSource))
            {
                throw new ArgumentException($"The source must be '{ConfigSource}' or '{AdminSource}'.", nameof(value));
            }

            field = value;
        }
    } = ConfigSource;
}
