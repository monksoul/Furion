// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Web.Authentication;
using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 认证入口地址拼接测试
/// </summary>
/// <remarks>
/// 覆盖宿主挂在子路径时的回调地址与防伪绑定 Cookie 路径。
/// </remarks>
public sealed class FurionAuthenticationEntryTests
{
    /// <summary>
    /// 验证防伪绑定 Cookie 路径包含宿主请求基址
    /// </summary>
    [Test]
    public async Task BuildBindingCookiePath_IncludesRequestPathBase()
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider()
        };
        context.Request.PathBase = "/app";

        await Assert.That(FurionAuthenticationEntry.BuildBindingCookiePath(context, "/furion")).IsEqualTo("/app/furion/auth");
    }

    /// <summary>
    /// 验证未挂子路径时防伪绑定 Cookie 路径保持默认前缀
    /// </summary>
    [Test]
    public async Task BuildBindingCookiePath_WithoutPathBase_UsesRoutePrefix()
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider()
        };

        await Assert.That(FurionAuthenticationEntry.BuildBindingCookiePath(context, "/furion")).IsEqualTo("/furion/auth");
        await Assert.That(FurionAuthenticationEntry.BuildBindingCookiePath(context, "/apps")).IsEqualTo("/apps/auth");
    }

    /// <summary>
    /// 验证本机回环请求推导的回调地址包含宿主请求基址
    /// </summary>
    [Test]
    public async Task BuildCallbackUri_LoopbackHost_IncludesRequestPathBase()
    {
        var options = new FurionOptions();
        var context = CreateContext(options);
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("localhost:5080");
        context.Request.PathBase = "/app";

        await Assert.That(FurionAuthenticationEntry.BuildCallbackUri(context, "acme-auth")).IsEqualTo("http://localhost:5080/app/furion/auth/acme-auth/callback");
    }

    /// <summary>
    /// 验证配置公共基地址后回调地址仍包含宿主请求基址
    /// </summary>
    [Test]
    public async Task BuildCallbackUri_ConfiguredBaseUrl_IncludesRequestPathBase()
    {
        var options = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                AuthenticationCallbackBaseUrl = "https://app.example.com",
            },
        };
        var context = CreateContext(options);
        context.Request.Host = new HostString("internal.example.com");
        context.Request.PathBase = "/app";

        await Assert.That(FurionAuthenticationEntry.BuildCallbackUri(context, "acme-auth")).IsEqualTo("https://app.example.com/app/furion/auth/acme-auth/callback");
    }

    /// <summary>
    /// 验证未配置公共基地址且主机不是回环地址时不推导回调地址
    /// </summary>
    [Test]
    public async Task BuildCallbackUri_NonLoopbackHostWithoutConfiguredBase_ReturnsNull()
    {
        var options = new FurionOptions();
        var context = CreateContext(options);
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("app.example.com");

        await Assert.That(FurionAuthenticationEntry.BuildCallbackUri(context, "acme-auth")).IsNull();
    }

    /// <summary>
    /// 验证请求签名随机串池被占满时 OAuth state 仍可用
    /// </summary>
    /// <remarks>
    /// state 使用独立的一次性记录池，签名随机串池写满不影响登录回调。
    /// state 必须使用独立的一次性记录池，登录可用性不被其他子系统挤占。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OAuthState_DefaultPartitionFull_DoesNotRejectNewState(CancellationToken cancellationToken)
    {
        var clock = new FixedTimeProvider(DateTimeOffset.UnixEpoch.AddDays(20_000));
        var options = new FurionOptions();
        options.RequestSecurity.SignatureNoncePartitionCapacity = 4;
        var shared = new FurionRequestNonceStore(clock, options, maxEntries: 4);
        for (var index = 0; index < 4; index++)
        {
            await Assert.That(shared.TryConsume("signature-nonce-" + index, 300, "SIG")).IsFalse();
        }

        await Assert.That(shared.TryConsume("signature-nonce-overflow", 300, "SIG")).IsTrue();

        await using var harness = await ProtectorHarness.CreateAsync(clock, shared);
        var state = harness.Protector.Create("google", "https://app.example.com/cb", "binding-1");

        await Assert.That(harness.Protector.TryConsume(state, "google", "binding-1", out var redirectUri)).IsTrue();
        await Assert.That(redirectUri).IsEqualTo("https://app.example.com/cb");
        await Assert.That(harness.Protector.TryConsume(state, "google", "binding-1", out _)).IsFalse();
    }

    /// <summary>
    /// 验证 state 一次性记录仍按提供者分区且单分区写满不影响其他提供者
    /// </summary>
    /// <remarks>
    /// 专用记录池容量 8192，每提供者分区上限 2048。
    /// 同一提供者写满只拒绝该提供者的新 state，其他提供者照常受理。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OAuthState_ProviderPartitionFull_DoesNotRejectOtherProvider(CancellationToken cancellationToken)
    {
        var clock = new FixedTimeProvider(DateTimeOffset.UnixEpoch.AddDays(20_000));
        await using var harness = await ProtectorHarness.CreateAsync(clock, shared: null);
        var protector = harness.Protector;
        var capacity = FurionAuthenticationEntryModule.ExternalLoginStateNonceCapacity / 4;

        for (var index = 0; index < capacity; index++)
        {
            var state = protector.Create("google", "https://app.example.com/cb", "binding-1");
            await Assert.That(protector.TryConsume(state, "google", "binding-1", out _)).IsTrue();
        }

        var overflow = protector.Create("google", "https://app.example.com/cb", "binding-1");
        await Assert.That(protector.TryConsume(overflow, "google", "binding-1", out _)).IsFalse();

        var github = protector.Create("github", "https://app.example.com/cb", "binding-1");
        await Assert.That(protector.TryConsume(github, "github", "binding-1", out _)).IsTrue();
    }

    /// <summary>
    /// 验证并发消费不同 state 时各自只成功一次
    /// </summary>
    /// <remarks>
    /// 记录池必须线程安全，并发消费不同 state 不得互相误判为重放。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OAuthState_ConcurrentConsume_AcceptsEachStateOnce(CancellationToken cancellationToken)
    {
        var clock = new FixedTimeProvider(DateTimeOffset.UnixEpoch.AddDays(20_000));
        await using var harness = await ProtectorHarness.CreateAsync(clock, shared: null);
        var protector = harness.Protector;
        var states = new string[64];
        for (var index = 0; index < states.Length; index++)
        {
            states[index] = protector.Create("google", "https://app.example.com/cb", "binding-" + index);
        }

        var firstRound = new bool[states.Length];
        await Parallel.ForAsync(0, states.Length, cancellationToken, (index, token) =>
        {
            _ = token;
            firstRound[index] = protector.TryConsume(states[index], "google", "binding-" + index, out _);
            return ValueTask.CompletedTask;
        });

        for (var index = 0; index < states.Length; index++)
        {
            await Assert.That(firstRound[index]).IsTrue();
        }

        var secondRound = new bool[states.Length];
        await Parallel.ForAsync(0, states.Length, cancellationToken, (index, token) =>
        {
            _ = token;
            secondRound[index] = protector.TryConsume(states[index], "google", "binding-" + index, out _);
            return ValueTask.CompletedTask;
        });

        for (var index = 0; index < states.Length; index++)
        {
            await Assert.That(secondRound[index]).IsFalse();
        }
    }

    /// <summary>
    /// 创建带大脑配置的请求上下文
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <returns>请求上下文</returns>
    private static DefaultHttpContext CreateContext(FurionOptions options) => new()
    {
        RequestServices = new ServiceCollection().AddSingleton(options).BuildServiceProvider()
    };

    /// <summary>
    /// 认证入口保护器的测试装配
    /// </summary>
    /// <remarks>
    /// 走真实模块的 ConfigureBuilder 装配，验证生产 DI 口径而不是手工构造。
    /// 临时内容根只供数据保护密钥环落盘，用完随夹具删除。
    /// </remarks>
    private sealed class ProtectorHarness : IAsyncDisposable
    {
        /// <summary>
        /// 服务提供程序
        /// </summary>
        private readonly ServiceProvider _provider;

        /// <summary>
        /// 临时内容根
        /// </summary>
        private readonly string _contentRoot;

        /// <summary>
        /// 初始化测试装配
        /// </summary>
        /// <param name="provider">服务提供程序</param>
        /// <param name="contentRoot">临时内容根</param>
        /// <param name="protector">状态保护器</param>
        private ProtectorHarness(ServiceProvider provider, string contentRoot, FurionExternalLoginStateProtector protector)
        {
            _provider = provider;
            _contentRoot = contentRoot;
            Protector = protector;
        }

        /// <summary>
        /// 状态保护器
        /// </summary>
        public FurionExternalLoginStateProtector Protector { get; }

        /// <summary>
        /// 走真实模块装配创建状态保护器
        /// </summary>
        /// <param name="clock">时钟</param>
        /// <param name="shared">请求签名共用的随机串记录，空表示未登记</param>
        /// <returns>测试装配</returns>
        public static Task<ProtectorHarness> CreateAsync(TimeProvider clock, FurionRequestNonceStore? shared)
        {
            var contentRoot = Path.Combine(Path.GetTempPath(), "furion-auth-entry-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(contentRoot);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = contentRoot,
                EnvironmentName = "Development"
            });
            builder.Services.AddSingleton(clock);
            builder.Services.AddSingleton(new FurionOptions());
            if (shared is not null)
            {
                builder.Services.AddSingleton(shared);
            }

            var moduleContext = new FurionModuleBuilderContext(null, builder.Services, builder.Environment,
                builder.Logging, builder.Configuration, new FurionOptions(), NullLoggerFactory.Instance);
            new FurionAuthenticationEntryModule().ConfigureBuilder(moduleContext);
            var provider = builder.Services.BuildServiceProvider();
            return Task.FromResult(new ProtectorHarness(provider, contentRoot,
                provider.GetRequiredService<FurionExternalLoginStateProtector>()));
        }

        /// <summary>
        /// 释放服务提供程序并删除临时内容根
        /// </summary>
        /// <returns>完成释放的任务</returns>
        public async ValueTask DisposeAsync()
        {
            await _provider.DisposeAsync();
            if (Directory.Exists(_contentRoot))
            {
                Directory.Delete(_contentRoot, recursive: true);
            }
        }
    }

    /// <summary>
    /// 固定当前时间的时钟
    /// </summary>
    /// <param name="utcNow">固定时间</param>
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
