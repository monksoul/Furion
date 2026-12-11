// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 初始化请求
/// </summary>
/// <param name="Token">初始化令牌</param>
/// <param name="Username">管理员用户名</param>
/// <param name="DisplayName">管理员显示名，空时使用用户名</param>
/// <param name="Password">管理员口令</param>
public sealed record SetupInitializeRequest(
    [Required]
    string Token,

    [Required]
    [StringLength(FurionIdentityUsernamePolicy.MaximumLength, MinimumLength = FurionIdentityUsernamePolicy.MinimumLength)]
    [RegularExpression(FurionIdentityUsernamePolicy.Pattern)]
    string Username,

    [StringLength(64)]
    string? DisplayName,

    [Required]
    string Password);
