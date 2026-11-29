// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Identity;
using System.Runtime.CompilerServices;

namespace Furion.Identity.Security;

/// <summary>
/// 登录失败的计时均衡器
/// </summary>
/// <remarks>
/// 用户不存在时同样执行一次口令校验，响应耗时与口令错误一致。
/// </remarks>
internal static class FurionIdentityTimingEqualizer
{
    /// <summary>
    /// 占位用户，只承载占位哈希
    /// </summary>
    private static readonly FurionIdentityUser s_dummyUser = new();

    /// <summary>
    /// 每个哈希器对应的占位哈希
    /// </summary>
    private static readonly ConditionalWeakTable<IPasswordHasher<FurionIdentityUser>, StrongBox<string>> s_dummyPasswordHashes = new();

    /// <summary>
    /// 用真实哈希器生成占位哈希
    /// </summary>
    /// <param name="hasher">口令哈希器</param>
    /// <exception cref="ArgumentNullException">哈希器为空时抛出</exception>
    public static void Prepare(IPasswordHasher<FurionIdentityUser> hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        _ = GetOrCreate(hasher);
    }

    /// <summary>
    /// 对不存在的账号消耗一次等价的口令校验时间
    /// </summary>
    /// <param name="hasher">口令哈希器</param>
    /// <param name="password">本次登录提交的口令</param>
    /// <exception cref="ArgumentNullException">哈希器为空时抛出</exception>
    public static void ConsumeVerificationTime(IPasswordHasher<FurionIdentityUser> hasher, string password)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        _ = hasher.VerifyHashedPassword(s_dummyUser, GetOrCreate(hasher).Value!, password);
    }

    /// <summary>
    /// 取哈希器对应的占位哈希
    /// </summary>
    /// <param name="hasher">口令哈希器</param>
    /// <returns>占位哈希</returns>
    private static StrongBox<string> GetOrCreate(IPasswordHasher<FurionIdentityUser> hasher)
        => s_dummyPasswordHashes.GetValue(
            hasher,
            static instance => new StrongBox<string>(instance.HashPassword(s_dummyUser, "furion-identity-timing-equalizer")));
}
