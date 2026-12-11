// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.RegularExpressions;

namespace Furion.Identity.Security;

/// <summary>
/// 身份域用户名规则
/// </summary>
/// <remarks>
/// 管理端点、首次初始化与登录入口共用同一套长度与字符规则。
/// </remarks>
internal static partial class FurionIdentityUsernamePolicy
{
    /// <summary>
    /// 用户名最小长度
    /// </summary>
    public const int MinimumLength = 3;

    /// <summary>
    /// 用户名最大长度
    /// </summary>
    public const int MaximumLength = 32;

    /// <summary>
    /// 用户名允许的字符模式
    /// </summary>
    public const string Pattern = "^[a-zA-Z][a-zA-Z0-9._-]*$";

    /// <summary>
    /// 判断用户名是否符合规则
    /// </summary>
    /// <param name="username">用户名，可为空</param>
    /// <returns>符合返回真</returns>
    public static bool IsValid(string? username) =>
        !string.IsNullOrWhiteSpace(username)
        && username.Length is >= MinimumLength and <= MaximumLength
        && UsernameRegex().IsMatch(username);

    /// <summary>
    /// 用户名校验正则
    /// </summary>
    /// <returns>正则对象</returns>
    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex UsernameRegex();
}
