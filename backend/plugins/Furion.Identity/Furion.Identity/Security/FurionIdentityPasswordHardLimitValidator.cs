// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Identity;

namespace Furion.Identity.Security;

/// <summary>
/// 口令长度上限与最小不同字符数校验器
/// </summary>
/// <remarks>
/// 原生口令校验器只管长度下界与字符类别。
/// 本校验器补长度上界与不同字符数下限。
/// 创建、重置与自助改密都经过本校验器。
/// </remarks>
internal sealed class FurionIdentityPasswordHardLimitValidator : IPasswordValidator<FurionIdentityUser>
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">口令为空时抛出</exception>
    public Task<IdentityResult> ValidateAsync(UserManager<FurionIdentityUser> manager, FurionIdentityUser user, string? password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length > FurionIdentityPasswordPolicy.MaximumLength)
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordHardLimit",
                Description = $"The password must be at most {FurionIdentityPasswordPolicy.MaximumLength} characters."
            }));
        }

        if (password.Distinct().Count() < FurionIdentityPasswordPolicy.MinimumDistinctCharacters)
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordHardLimit",
                Description = $"The password must contain at least {FurionIdentityPasswordPolicy.MinimumDistinctCharacters} distinct characters."
            }));
        }

        return Task.FromResult(IdentityResult.Success);
    }
}
