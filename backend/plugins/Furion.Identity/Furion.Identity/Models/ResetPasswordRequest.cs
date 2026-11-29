// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 重置口令请求
/// </summary>
/// <param name="NewPassword">新口令，8 到 128 个字符</param>
public sealed record ResetPasswordRequest(
    [Required]
    [StringLength(FurionIdentityPasswordPolicy.MaximumLength, MinimumLength = 8)]
    string NewPassword);
