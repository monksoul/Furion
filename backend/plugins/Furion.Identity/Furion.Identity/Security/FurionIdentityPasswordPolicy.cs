// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Security;

/// <summary>
/// 口令策略共用常量
/// </summary>
/// <remarks>
/// 硬性规则必须由 <see cref="FurionIdentityPasswordHardLimitValidator" /> 执行，否则弱口令能被创建出来。
/// </remarks>
internal static class FurionIdentityPasswordPolicy
{
    /// <summary>
    /// 口令最大长度
    /// </summary>
    /// <remarks>
    /// 超过本长度的口令会被拒绝。
    /// 登录、请求模型与硬性校验器共用本常量。
    /// </remarks>
    internal const int MaximumLength = FurionIdentityOptions.PasswordMaximumLength;

    /// <summary>
    /// 口令至少包含的不同字符数
    /// </summary>
    /// <remarks>
    /// 少于 4 个不同字符的口令会被拒绝。
    /// </remarks>
    internal const int MinimumDistinctCharacters = 4;
}
