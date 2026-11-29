// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Furion.Identity.Models;

/// <summary>
/// 修改用户请求
/// </summary>
/// <param name="DisplayName">显示名，最长 64 个字符</param>
/// <param name="Email">邮箱，可为空，最长 256 个字符</param>
/// <param name="IsEnabled">是否启用</param>
public sealed record UpdateUserRequest(
    [Required]
    [StringLength(64)]
    string DisplayName,

    [EmailAddress]
    [StringLength(256)]
    string? Email,

    [property: JsonRequired]
    bool IsEnabled);
