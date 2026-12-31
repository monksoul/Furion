// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;

namespace Furion.Sandbox.Models;

/// <summary>
/// 受信作者行
/// </summary>
/// <remarks>
/// 序列化后属性名为 camelCase。
/// </remarks>
/// <param name="Fingerprint">作者公钥指纹，64 字符大写十六进制</param>
/// <param name="Label">管理员可读标签，可为空</param>
/// <param name="Source">来源标识，config 为配置静态受信，admin 为运行时批准</param>
/// <param name="ApprovedBy">批准人，配置静态受信为空</param>
public sealed record FurionSandboxTrustedAuthorRow(
    string Fingerprint,
    string? Label,
    string Source,
    string? ApprovedBy);

/// <summary>
/// 批准受信作者请求体
/// </summary>
/// <remarks>
/// 指纹缺失、长度不是 64 字符或含非十六进制字符时返回 400。
/// 标签最长 64 字符。
/// </remarks>
/// <param name="Fingerprint">作者公钥指纹，64 字符十六进制，小写会转成大写</param>
/// <param name="Label">管理员可读标签，最长 64 字符，可为空</param>
public sealed record FurionSandboxApproveAuthorRequest(
    [Required(ErrorMessage = "Fingerprint is required.")]
    [StringLength(64, MinimumLength = 64, ErrorMessage = "Fingerprint must be a 64 character SHA-256 public key fingerprint.")]
    [RegularExpression("^[0-9A-Fa-f]{64}$", ErrorMessage = "Fingerprint must contain exactly 64 hexadecimal characters.")]
    string Fingerprint,
    [StringLength(64, ErrorMessage = "Label must be at most 64 characters.")]
    string? Label);

/// <summary>
/// 保留身份冲突的 409 响应体
/// </summary>
/// <remarks>
/// 序列化后属性名为 camelCase。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Reason">保留身份原因，reservedPrefix 或 reservedMountSlot</param>
/// <param name="Code">稳定错误码</param>
/// <param name="Message">异常消息</param>
public sealed record FurionSandboxIdentityDenial(
    string PluginId,
    string Reason,
    string Code,
    string Message);
