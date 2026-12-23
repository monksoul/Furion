// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 自助更新本人资料请求
/// </summary>
/// <param name="DisplayName">显示名，最长 64 个字符</param>
/// <param name="Email">邮箱，可为空，最长 256 个字符</param>
public sealed record UpdateProfileRequest(
    [Required]
    [StringLength(64)]
    string DisplayName,

    [EmailAddress]
    [StringLength(256)]
    string? Email);
