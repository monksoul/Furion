// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Identity;

namespace Furion.Identity.Security;

/// <summary>
/// 用户名与邮箱的规范化器
/// </summary>
/// <remarks>
/// 用户名去首尾空白并转大写，邮箱去首尾空白并转小写。
/// 大小写不同的用户名视为同一账号，存储仍保留原始大小写。
/// </remarks>
internal sealed class FurionIdentityLookupNormalizer : ILookupNormalizer
{
    /// <inheritdoc />
    public string? NormalizeName(string? name) => name?.Trim().ToUpperInvariant();

    /// <inheritdoc />
    public string? NormalizeEmail(string? email) => email?.Trim().ToLowerInvariant();
}
