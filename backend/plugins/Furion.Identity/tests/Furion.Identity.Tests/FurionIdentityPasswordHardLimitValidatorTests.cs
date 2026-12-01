// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;
using System.Text;

namespace Furion.Identity.Tests;

/// <summary>
/// 口令硬性上限与最低熵校验器测试
/// </summary>
/// <remarks>
/// 硬性判定只在 <see cref="FurionIdentityPasswordHardLimitValidator" /> 一处实现。
/// </remarks>
public sealed class FurionIdentityPasswordHardLimitValidatorTests
{
    /// <summary>
    /// 验证超长口令被拒绝
    /// </summary>
    [Test]
    public async Task ValidateAsync_TooLongPassword_Rejects()
    {
        var password = new StringBuilder();
        for (var index = 0; index < 300; index++)
        {
            password.Append((char)('a' + index % 26));
        }

        password.Append("A1!");

        var result = await ValidateAsync(password.ToString());

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Errors.Single().Description).Contains("at most 128");
    }

    /// <summary>
    /// 验证登录上限加一个字符被拒绝
    /// </summary>
    [Test]
    public async Task ValidateAsync_LoginLimitPlusOne_Rejects()
    {
        var password = "Aa1!" + new string(Enumerable.Range(0, 125).Select(static index => (char)('a' + index % 26)).ToArray());

        var result = await ValidateAsync(password);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Errors.Single().Description).Contains("at most 128");
    }

    /// <summary>
    /// 验证恰好等于登录上限的口令被接受
    /// </summary>
    [Test]
    public async Task ValidateAsync_LoginLimitExactly_Accepts()
    {
        var password = "Aa1!" + new string(Enumerable.Range(0, 124).Select(static index => (char)('a' + index % 26)).ToArray());

        var result = await ValidateAsync(password);

        await Assert.That(result.Succeeded).IsTrue();
    }

    /// <summary>
    /// 验证不同字符少于 4 个的口令被拒绝
    /// </summary>
    [Test]
    public async Task ValidateAsync_LowEntropyPassword_Rejects()
    {
        var result = await ValidateAsync("a1a1a1a1a1a1");

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Errors.Single().Description).Contains("at least 4 distinct characters");
    }

    /// <summary>
    /// 验证强口令满足硬性限制
    /// </summary>
    [Test]
    public async Task ValidateAsync_StrongPassword_Accepts()
    {
        var result = await ValidateAsync("Furion!2026-Strong");

        await Assert.That(result.Succeeded).IsTrue();
    }

    /// <summary>
    /// 用硬性上限校验器校验口令
    /// </summary>
    /// <param name="password">明文口令</param>
    /// <returns>Identity 校验结果</returns>
    private static Task<IdentityResult> ValidateAsync(string password)
        => new FurionIdentityPasswordHardLimitValidator().ValidateAsync(null!, new FurionIdentityUser(), password);
}
