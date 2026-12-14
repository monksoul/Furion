// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.DataProtection;

namespace Furion.Tests;

/// <summary>
/// 外部登录防伪状态保护器测试
/// </summary>
/// <remarks>
/// 状态串自带全部上下文，校验不依赖进程内表。
/// 覆盖往返、密钥环共享、绑定与提供者不匹配、过期、篡改与释放责任。
/// </remarks>
public sealed class FurionExternalLoginStateProtectorTests
{
    /// <summary>
    /// 验证状态串往返取回回调地址
    /// </summary>
    [Test]
    public async Task Create_TryConsume_RoundTripsRedirectUri()
    {
        var protector = Create();
        var state = protector.Create("google", "https://app.example.com/furion/auth/google/callback", "binding-1", "verifier-1");

        await Assert.That(protector.TryConsume(state, "google", "binding-1", out var redirectUri, out var codeVerifier)).IsTrue();
        await Assert.That(redirectUri).IsEqualTo("https://app.example.com/furion/auth/google/callback");
        await Assert.That(codeVerifier).IsEqualTo("verifier-1");
    }

    /// <summary>
    /// 验证状态串往返取回登录完成后的跳转地址
    /// </summary>
    [Test]
    public async Task Create_TryConsume_RoundTripsReturnTo()
    {
        var protector = Create();
        var state = protector.Create("google", "https://app.example.com/cb", "binding-1", "verifier-1", "/furion/zh-CN/login/callback/?returnTo=%2Ffurion%2Fzh-CN%2Fplugins%2F");

        await Assert.That(protector.TryConsume(state, "google", "binding-1", out _, out var codeVerifier, out var returnTo)).IsTrue();
        await Assert.That(codeVerifier).IsEqualTo("verifier-1");
        await Assert.That(returnTo).IsEqualTo("/furion/zh-CN/login/callback/?returnTo=%2Ffurion%2Fzh-CN%2Fplugins%2F");
    }

    /// <summary>
    /// 验证同一密钥环上的两个实例可互相解出状态串
    /// </summary>
    [Test]
    public async Task Create_SameKeyRingAcrossInstances_TryConsumeSucceeds()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-login-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var firstProvider = DataProtectionProvider.Create(
                new DirectoryInfo(directory),
                static configure => configure.SetApplicationName("Furion.ExternalLogin"));
            var secondProvider = DataProtectionProvider.Create(
                new DirectoryInfo(directory),
                static configure => configure.SetApplicationName("Furion.ExternalLogin"));
            var first = new FurionExternalLoginStateProtector(firstProvider, new FurionRequestNonceStore());
            var second = new FurionExternalLoginStateProtector(secondProvider, new FurionRequestNonceStore());
            var state = first.Create("google", "https://app.example.com/cb", "binding-1");

            await Assert.That(second.TryConsume(state, "google", "binding-1", out var redirectUri)).IsTrue();
            await Assert.That(redirectUri).IsEqualTo("https://app.example.com/cb");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                TestHelpers.TryDeleteDirectory(directory, wait: true);
            }
        }
    }

    /// <summary>
    /// 验证绑定串、提供者与非法串都判失败
    /// </summary>
    [Test]
    public async Task TryConsume_RejectsBindingAndProviderMismatch()
    {
        var protector = Create();
        var state = protector.Create("google", "https://app.example.com/cb", "binding-1");

        await Assert.That(protector.TryConsume(state, "google", "binding-2", out _)).IsFalse();
        await Assert.That(protector.TryConsume(state, "github", "binding-1", out _)).IsFalse();
        await Assert.That(protector.TryConsume(null, "google", "binding-1", out _)).IsFalse();
        await Assert.That(protector.TryConsume("not-a-state", "google", "binding-1", out _)).IsFalse();
    }

    /// <summary>
    /// 验证一次性记录为空时构造抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullNonceStore_Throws()
    {
        var exception = (await Assert.That(() => new FurionExternalLoginStateProtector(
                new EphemeralDataProtectionProvider(),
                null!))
            .ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("nonces");
    }

    /// <summary>
    /// 验证同一个状态串只能消费一次
    /// </summary>
    [Test]
    public async Task TryConsume_SameStateTwice_SecondFails()
    {
        var clock = new MutableTimeProvider { UtcNow = DateTimeOffset.UnixEpoch };
        var nonces = new FurionRequestNonceStore(clock);
        var protector = Create(clock, nonces);
        var state = protector.Create("google", "https://app.example.com/cb", "binding-1");

        await Assert.That(protector.TryConsume(state, "google", "binding-1", out _)).IsTrue();
        await Assert.That(protector.TryConsume(state, "google", "binding-1", out _)).IsFalse();
    }

    /// <summary>
    /// 验证未显式提供一次性记录时同一状态串也只能消费一次
    /// </summary>
    [Test]
    public async Task TryConsume_SameStateTwice_SecondFails_WhenNoNonceStoreWasProvided()
    {
        var protector = Create();
        var state = protector.Create("google", "https://app.example.com/cb", "binding-1");

        await Assert.That(protector.TryConsume(state, "google", "binding-1", out _)).IsTrue();
        await Assert.That(protector.TryConsume(state, "google", "binding-1", out _)).IsFalse();
    }

    /// <summary>
    /// 验证超过十分钟的状态被判失败
    /// </summary>
    [Test]
    public async Task TryConsume_RejectsExpiredState()
    {
        var clock = new MutableTimeProvider { UtcNow = DateTimeOffset.UnixEpoch };
        var protector = Create(clock);
        var state = protector.Create("google", "https://app.example.com/cb", "binding-1");

        clock.UtcNow = DateTimeOffset.UnixEpoch.AddMinutes(11);

        await Assert.That(protector.TryConsume(state, "google", "binding-1", out _)).IsFalse();
    }

    /// <summary>
    /// 验证篡改状态串被判失败
    /// </summary>
    [Test]
    public async Task TryConsume_RejectsTamperedState()
    {
        var protector = Create();
        var state = protector.Create("google", "https://app.example.com/cb", "binding-1");
        var tampered = state[..^2] + (state[^2] == 'A' ? "BB" : "AA");

        await Assert.That(protector.TryConsume(tampered, "google", "binding-1", out _)).IsFalse();
    }

    /// <summary>
    /// 验证持有提供程序时释放保护器会释放提供程序
    /// </summary>
    [Test]
    public async Task Dispose_OwnedProvider_DisposesProvider()
    {
        var provider = new TrackingProtectionProvider();
        using (var protector = new FurionExternalLoginStateProtector(provider, new FurionRequestNonceStore(), ownsProtectionProvider: true))
        {
            _ = protector.Create("google", "https://app.example.com/cb", "binding-1");
        }

        await Assert.That(provider.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证不持有提供程序时释放保护器不释放提供程序
    /// </summary>
    [Test]
    public async Task Dispose_NotOwnedProvider_KeepsProvider()
    {
        var provider = new TrackingProtectionProvider();
        var protector = new FurionExternalLoginStateProtector(provider, new FurionRequestNonceStore());
        protector.Dispose();

        await Assert.That(provider.Disposed).IsFalse();
    }

    /// <summary>
    /// 创建使用临时密钥环的保护器
    /// </summary>
    /// <param name="timeProvider">时钟，默认空，为空时使用系统时钟</param>
    /// <param name="nonces">已用状态串记录，默认空，为空时新建默认记录</param>
    /// <returns>状态保护器</returns>
    private static FurionExternalLoginStateProtector Create(TimeProvider? timeProvider = null, FurionRequestNonceStore? nonces = null) =>
        new(new EphemeralDataProtectionProvider(), nonces ?? new FurionRequestNonceStore(timeProvider), timeProvider);

    /// <summary>
    /// 记录释放状态的临时数据保护提供程序
    /// </summary>
    private sealed class TrackingProtectionProvider : IDataProtectionProvider, IDisposable
    {
        /// <summary>
        /// 底层临时提供程序
        /// </summary>
        private readonly EphemeralDataProtectionProvider _inner = new();

        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public IDataProtector CreateProtector(string purpose) => _inner.CreateProtector(purpose);

        /// <inheritdoc />
        public void Dispose() => Disposed = true;
    }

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
