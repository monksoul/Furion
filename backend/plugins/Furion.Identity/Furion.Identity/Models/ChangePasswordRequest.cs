// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 自助改密请求
/// </summary>
/// <param name="CurrentPassword">当前口令</param>
/// <param name="NewPassword">新口令，8 到 128 个字符</param>
public sealed record ChangePasswordRequest(
    [Required]
    [StringLength(FurionIdentityPasswordPolicy.MaximumLength, MinimumLength = 1)]
    string CurrentPassword,
    [Required]
    [StringLength(FurionIdentityPasswordPolicy.MaximumLength, MinimumLength = 8)]
    string NewPassword);
