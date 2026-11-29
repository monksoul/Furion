// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 身份域登录请求
/// </summary>
/// <remarks>
/// 用户名或口令为空白或超长时登录失败。
/// </remarks>
/// <param name="Username">用户名，最长 32 个字符</param>
/// <param name="Password">口令，最长 128 个字符</param>
internal sealed record IdentityCredentials(
    [Required]
    [StringLength(32)]
    string Username,
    [Required]
    [StringLength(FurionIdentityOptions.PasswordMaximumLength)]
    string Password);
