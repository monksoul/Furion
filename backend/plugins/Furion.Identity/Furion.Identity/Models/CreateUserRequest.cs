// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 创建用户请求
/// </summary>
/// <param name="Username">用户名，3 到 32 个字符，以字母开头，只能包含字母、数字、点、下划线和短横线</param>
/// <param name="DisplayName">显示名，最长 64 个字符</param>
/// <param name="Email">邮箱，可为空，最长 256 个字符</param>
/// <param name="Password">口令，8 到 128 个字符</param>
public sealed record CreateUserRequest(
    [Required]
    [StringLength(FurionIdentityUsernamePolicy.MaximumLength, MinimumLength = FurionIdentityUsernamePolicy.MinimumLength)]
    [RegularExpression(FurionIdentityUsernamePolicy.Pattern)]
    string Username,

    [Required]
    [StringLength(64)]
    string DisplayName,

    [EmailAddress]
    [StringLength(256)]
    string? Email,

    [Required]
    [StringLength(FurionIdentityOptions.PasswordMaximumLength, MinimumLength = 8)]
    string Password);
