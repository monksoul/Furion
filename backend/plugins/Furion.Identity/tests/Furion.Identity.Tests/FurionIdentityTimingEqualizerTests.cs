// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;

namespace Furion.Identity.Tests;

/// <summary>
/// 登录计时均衡器的测试
/// </summary>
/// <remarks>
/// 未知账号也要付一次口令校验的时间，但校验一侧不许再做哈希计算。
/// </remarks>
public sealed class FurionIdentityTimingEqualizerTests
{
    /// <summary>
    /// 启动期用真实哈希器预热，校验路径不做任何哈希计算
    /// </summary>
    [Test]
    public async Task ConsumeVerificationTime_DoesNotHashOnRequestPath()
    {
        var hasher = new CountingPasswordHasher();
        FurionIdentityTimingEqualizer.Prepare(hasher);
        var hashesAfterPrepare = hasher.HashCalls;

        FurionIdentityTimingEqualizer.ConsumeVerificationTime(hasher, "any-password");
        FurionIdentityTimingEqualizer.ConsumeVerificationTime(hasher, "another-password");

        await Assert.That(hashesAfterPrepare).IsEqualTo(1);
        await Assert.That(hasher.HashCalls).IsEqualTo(hashesAfterPrepare);
        await Assert.That(hasher.VerifyCalls).IsEqualTo(2);
    }

    /// <summary>
    /// 统计口令哈希与校验次数的哈希器替身
    /// </summary>
    private sealed class CountingPasswordHasher : IPasswordHasher<Data.FurionIdentityUser>
    {
        /// <summary>
        /// 真实哈希器，保证占位哈希格式合法
        /// </summary>
        private readonly PasswordHasher<Data.FurionIdentityUser> _inner = new();

        /// <summary>
        /// 哈希调用次数
        /// </summary>
        public int HashCalls { get; private set; }

        /// <summary>
        /// 校验调用次数
        /// </summary>
        public int VerifyCalls { get; private set; }

        /// <inheritdoc />
        public string HashPassword(Data.FurionIdentityUser user, string password)
        {
            HashCalls++;
            return _inner.HashPassword(user, password);
        }

        /// <inheritdoc />
        public PasswordVerificationResult VerifyHashedPassword(Data.FurionIdentityUser user, string hashedPassword, string providedPassword)
        {
            VerifyCalls++;
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
