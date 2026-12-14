// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 外部登录完成码存储测试
/// </summary>
/// <remarks>
/// 覆盖一次性消费、提供方绑定与过期。
/// </remarks>
public sealed class FurionExternalLoginExchangeStoreTests
{
    /// <summary>
    /// 验证完成码只能由对应提供方兑换一次
    /// </summary>
    [Test]
    public async Task Take_ReturnsResponseOnceAndBindsProvider()
    {
        var store = new FurionExternalLoginExchangeStore();
        var code = store.Issue("github-auth", Response("github-user"));

        await Assert.That(store.Take("other-auth", code)).IsNull();
        var response = store.Take("github-auth", code);
        await Assert.That(response).IsNotNull();
        await Assert.That(response!.Username).IsEqualTo("github-user");
        await Assert.That(store.Take("github-auth", code)).IsNull();
    }

    /// <summary>
    /// 验证过期完成码不能兑换
    /// </summary>
    [Test]
    public async Task Take_RejectsExpiredCode()
    {
        var clock = new MutableTimeProvider { UtcNow = DateTimeOffset.UnixEpoch };
        var store = new FurionExternalLoginExchangeStore(clock);
        var code = store.Issue("github-auth", Response("github-user"));
        clock.UtcNow = DateTimeOffset.UnixEpoch + FurionExternalLoginExchangeStore.Lifetime + TimeSpan.FromSeconds(1);

        await Assert.That(store.Take("github-auth", code)).IsNull();
    }

    /// <summary>
    /// 验证空完成码不能兑换
    /// </summary>
    [Test]
    public async Task Take_RejectsMissingCode()
    {
        var store = new FurionExternalLoginExchangeStore();
        await Assert.That(store.Take("github-auth", null)).IsNull();
        await Assert.That(store.Take("github-auth", " ")).IsNull();
        await Assert.That(store.Take(" ", "code")).IsNull();
    }

    /// <summary>
    /// 构造登录成功响应
    /// </summary>
    /// <param name="username">用户名</param>
    /// <returns>登录成功响应</returns>
    private static FurionLoginResponse Response(string username)
        => new(
            new FurionTokenPair("access-" + username, "refresh-" + username, DateTimeOffset.UtcNow.AddHours(1)),
            username,
            username + " User",
            ["admin"]);

    /// <summary>
    /// 可改写当前时间的时钟
    /// </summary>
    private sealed class MutableTimeProvider : TimeProvider
    {
        /// <summary>
        /// 当前时间
        /// </summary>
        public DateTimeOffset UtcNow { get; set; }

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
