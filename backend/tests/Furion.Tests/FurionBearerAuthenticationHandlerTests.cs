// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace Furion.Tests;

/// <summary>
/// Furion Bearer 认证处理器与授权策略测试
/// </summary>
/// <remarks>
/// 认证侧覆盖无授权头、令牌有效、令牌无效、守门缺失与守门挂死。
/// 授权侧覆盖登录用户与已验签互调调用方的放行和拒绝。
/// </remarks>
public sealed class FurionBearerAuthenticationHandlerTests
{
    /// <summary>
    /// 无授权头时返回无结果，不调用守门
    /// </summary>
    [Test]
    public async Task Authenticate_NoAuthorizationHeader_ReturnsNoResult()
    {
        var gate = new RecordingGate(_ => null);
        var result = await InvokeAsync(gate, http => { });

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.None).IsTrue();
        await Assert.That(gate.ValidateCalls).IsEqualTo(0);
    }

    /// <summary>
    /// 令牌校验通过时产出原生主体
    /// </summary>
    [Test]
    public async Task Authenticate_ValidToken_SucceedsWithPrincipal()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "furion"));
        var result = await InvokeAsync(new RecordingGate(_ => principal), http => http.Request.Headers.Authorization = "Bearer good");

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Ticket!.Principal.FindFirst(ClaimTypes.NameIdentifier)!.Value).IsEqualTo("7");
    }

    /// <summary>
    /// 令牌无效时失败
    /// </summary>
    [Test]
    public async Task Authenticate_InvalidToken_Fails()
    {
        var result = await InvokeAsync(new RecordingGate(_ => null), http => http.Request.Headers.Authorization = "Bearer bad");

        await Assert.That(result.Failure).IsNotNull();
    }

    /// <summary>
    /// 未注册守门时失败关闭
    /// </summary>
    [Test]
    public async Task Authenticate_GateMissing_Fails()
    {
        var result = await InvokeAsync(null, http => http.Request.Headers.Authorization = "Bearer good");

        await Assert.That(result.Failure).IsNotNull();
    }

    /// <summary>
    /// 解析守门抛异常时失败关闭为 401，不把异常抛给调用方
    /// </summary>
    /// <remarks>
    /// 多个认证插件同时提供守门时，动态服务解析异常必须收敛成认证失败而不是 500。
    /// </remarks>
    [Test]
    public async Task Authenticate_GateResolutionThrows_FailsClosedNotThrow()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new FurionOptions());
        var handler = new FurionBearerAuthenticationHandler(new TestOptionsMonitor(new FurionBearerOptions()), NullLoggerFactory.Instance, UrlEncoder.Default);
        var http = new DefaultHttpContext { RequestServices = new ThrowingGateProvider(services.BuildServiceProvider()) };
        http.Request.Headers.Authorization = "Bearer good";
        var scheme = new AuthenticationScheme(FurionDefaults.BearerAuthenticationScheme, FurionDefaults.BearerAuthenticationScheme, typeof(FurionBearerAuthenticationHandler));
        await handler.InitializeAsync(scheme, http);

        var result = await handler.AuthenticateAsync();

        await Assert.That(result.Failure).IsNotNull();
        await Assert.That(result.Failure!.Message).IsEqualTo(FurionAuthenticationErrorCodes.GateFaulted);
    }

    /// <summary>
    /// 已认证用户满足 Furion 策略
    /// </summary>
    [Test]
    public async Task Authorization_AuthenticatedUser_Succeeds()
    {
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "furion"));

        var context = await AuthorizeAsync(http, FurionDefaults.BrainId);

        await Assert.That(context.HasSucceeded).IsTrue();
    }

    /// <summary>
    /// 已验签互调调用方访问普通插件端点时拒绝
    /// </summary>
    [Test]
    public async Task Authorization_VerifiedInteropCaller_PlainPluginEndpoint_Denied()
    {
        var http = new DefaultHttpContext();
        http.Features.Set<IFurionPluginCallerFeature>(new FurionPluginCallerFeature("alpha", null));

        var context = await AuthorizeAsync(http, "demo");

        await Assert.That(context.HasSucceeded).IsFalse();
    }

    /// <summary>
    /// 已验签互调调用方访问声明互调的插件端点时放行
    /// </summary>
    [Test]
    public async Task Authorization_VerifiedInteropCaller_InteropEndpoint_Succeeds()
    {
        var http = new DefaultHttpContext();
        http.Features.Set<IFurionPluginCallerFeature>(new FurionPluginCallerFeature("alpha", null));

        var context = await AuthorizeAsync(http, "demo", interopOnly: true);

        await Assert.That(context.HasSucceeded).IsTrue();
    }

    /// <summary>
    /// 互调端点声明的调用方名单不含当前调用方时拒绝
    /// </summary>
    [Test]
    public async Task Authorization_VerifiedInteropCaller_NotInCallerList_Denied()
    {
        var http = new DefaultHttpContext();
        http.Features.Set<IFurionPluginCallerFeature>(new FurionPluginCallerFeature("alpha", null));

        var context = await AuthorizeAsync(http, "demo", interopCallers: ["beta"]);

        await Assert.That(context.HasSucceeded).IsFalse();
    }

    /// <summary>
    /// 已验签互调调用方不构成大脑端点的用户授权面
    /// </summary>
    [Test]
    public async Task Authorization_VerifiedInteropCaller_BrainEndpoint_Denied()
    {
        var http = new DefaultHttpContext();
        http.Features.Set<IFurionPluginCallerFeature>(new FurionPluginCallerFeature("alpha", null));

        var context = await AuthorizeAsync(http, FurionDefaults.BrainId);

        await Assert.That(context.HasSucceeded).IsFalse();
    }

    /// <summary>
    /// 无用户且无互调调用方时拒绝
    /// </summary>
    [Test]
    public async Task Authorization_Anonymous_Denied()
    {
        var context = await AuthorizeAsync(new DefaultHttpContext(), "demo");

        await Assert.That(context.HasSucceeded).IsFalse();
    }

    /// <summary>
    /// 同一请求内重复认证复用结果，守门只调用一次
    /// </summary>
    [Test]
    public async Task Authenticate_Twice_ReusesResult()
    {
        var gate = new RecordingGate(static _ => new ClaimsPrincipal(new ClaimsIdentity("test")));
        var services = new ServiceCollection();
        services.AddSingleton(new FurionOptions());
        services.AddSingleton<IFurionAuthenticationGate>(gate);
        var handler = new FurionBearerAuthenticationHandler(new TestOptionsMonitor(new FurionBearerOptions()), NullLoggerFactory.Instance, UrlEncoder.Default);
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        http.Request.Headers.Authorization = "Bearer good";
        var scheme = new AuthenticationScheme(FurionDefaults.BearerAuthenticationScheme, FurionDefaults.BearerAuthenticationScheme, typeof(FurionBearerAuthenticationHandler));
        await handler.InitializeAsync(scheme, http);

        var first = await handler.AuthenticateAsync();
        var second = await handler.AuthenticateAsync();

        await Assert.That(first.Succeeded).IsTrue();
        await Assert.That(second.Succeeded).IsTrue();
        await Assert.That(gate.ValidateCalls).IsEqualTo(1);
    }

    /// <summary>
    /// 注册守门到请求服务后调用处理器
    /// </summary>
    /// <param name="gate">认证守门替身，空时不注册守门</param>
    /// <param name="configure">请求配置</param>
    /// <param name="invocationTimeout">插件边界调用限时，空时取 30 秒</param>
    /// <returns>认证结果</returns>
    private static async Task<AuthenticateResult> InvokeAsync(IFurionAuthenticationGate? gate, Action<HttpContext> configure, TimeSpan? invocationTimeout = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                InvocationTimeout = invocationTimeout ?? TimeSpan.FromSeconds(30),
            },
        });
        if (gate is not null)
        {
            services.AddSingleton(gate);
        }

        var handler = new FurionBearerAuthenticationHandler(new TestOptionsMonitor(new FurionBearerOptions()), NullLoggerFactory.Instance, UrlEncoder.Default);
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        configure(http);
        var scheme = new AuthenticationScheme(FurionDefaults.BearerAuthenticationScheme, FurionDefaults.BearerAuthenticationScheme, typeof(FurionBearerAuthenticationHandler));
        await handler.InitializeAsync(scheme, http);
        return await handler.AuthenticateAsync();
    }

    /// <summary>
    /// 执行 Furion 授权要求判定
    /// </summary>
    /// <param name="http">HTTP 上下文</param>
    /// <param name="endpointPluginId">端点归属插件标识</param>
    /// <param name="interopOnly">端点是否只接受已验签互调调用方，默认 false</param>
    /// <param name="interopCallers">端点允许的互调调用方名单</param>
    /// <returns>授权上下文</returns>
    private static async Task<AuthorizationHandlerContext> AuthorizeAsync(HttpContext http, string endpointPluginId, bool interopOnly = false, IReadOnlyList<string>? interopCallers = null)
    {
        http.SetEndpoint(new Endpoint(static _ => Task.CompletedTask, new EndpointMetadataCollection(new FurionPluginEndpointMetadata(endpointPluginId, InteropOnly: interopOnly, InteropCallers: interopCallers)), "test"));
        var handler = new FurionAuthorizationHandler(new HttpContextAccessor { HttpContext = http }, NullLogger<FurionAuthorizationHandler>.Instance);
        var context = new AuthorizationHandlerContext([FurionAuthorizationRequirement.Instance], http.User, null);
        await handler.HandleAsync(context);
        return context;
    }

    /// <summary>
    /// 守门挂死时看门狗限时处理，认证失败关闭且不抛异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Authenticate_HangingGate_FailsClosedWithinTimeout(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = await InvokeAsync(new HangingGate(), http => http.Request.Headers.Authorization = "Bearer good", TimeSpan.FromMilliseconds(300))
            .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        stopwatch.Stop();

        await Assert.That(result.Failure).IsNotNull();
        await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(10)).IsTrue().Because($"the hanging gate was not bounded by the configured 300ms watchdog: {stopwatch.Elapsed}");
    }

    /// <summary>
    /// 记录令牌校验调用次数的认证守门假件
    /// </summary>
    /// <remarks>
    /// 实现认证守门契约，校验结果由构造传入的委托决定。
    /// 每次校验累加 ValidateCalls，供断言确认处理器是否调用了守门。
    /// </remarks>
    private sealed class RecordingGate : IFurionAuthenticationGate
    {
        /// <summary>
        /// 主体签发委托
        /// </summary>
        private readonly Func<string, ClaimsPrincipal?> validator;

        /// <summary>
        /// 校验调用次数
        /// </summary>
        public int ValidateCalls { get; private set; }

        /// <summary>
        /// 构造守门替身
        /// </summary>
        /// <param name="validator">按令牌返回主体，空表示令牌无效</param>
        public RecordingGate(Func<string, ClaimsPrincipal?> validator)
        {
            this.validator = validator;
        }

        /// <inheritdoc />
        public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
        {
            ValidateCalls++;
            return Task.FromResult(validator(token));
        }

        /// <inheritdoc />
        public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    /// <summary>
    /// 永不返回的认证守门假件
    /// </summary>
    /// <remarks>
    /// 两次校验都挂起直到取消令牌触发。
    /// 验证看门狗限时处理，看门狗指宿主侧监控卡死并限时介入的机制，超时后认证失败关闭。
    /// </remarks>
    private sealed class HangingGate : IFurionAuthenticationGate
    {
        /// <inheritdoc />
        public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ContinueWith(static _ => (ClaimsPrincipal?)null, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        /// <inheritdoc />
        public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default) =>
            Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ContinueWith(static _ => false, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>
    /// 解析认证守门时抛异常的请求服务提供器
    /// </summary>
    /// <remarks>
    /// 其余服务回退到内层提供器，只有守门类型抛出，用来复现守门解析故障。
    /// </remarks>
    /// <param name="inner">内层服务提供器</param>
    private sealed class ThrowingGateProvider(IServiceProvider inner) : IServiceProvider
    {
        /// <summary>
        /// 解析服务
        /// </summary>
        /// <param name="serviceType">服务类型</param>
        /// <returns>服务实例</returns>
        /// <exception cref="InvalidOperationException">解析认证守门时抛出</exception>
        public object? GetService(Type serviceType) => serviceType == typeof(IFurionAuthenticationGate)
            ? throw new InvalidOperationException("The authentication gate provider failed.")
            : inner.GetService(serviceType);
    }

    /// <summary>
    /// 返回固定选项值的选项监控假件
    /// </summary>
    /// <remarks>
    /// 实现 IOptionsMonitor，CurrentValue 固定为构造传入的选项。
    /// OnChange 不注册监听，直接返回空释放器。
    /// </remarks>
    private sealed class TestOptionsMonitor : IOptionsMonitor<FurionBearerOptions>
    {
        /// <summary>
        /// 构造选项监控
        /// </summary>
        /// <param name="value">当前选项值</param>
        public TestOptionsMonitor(FurionBearerOptions value) => CurrentValue = value;

        /// <inheritdoc />
        public FurionBearerOptions Get(string? name) => CurrentValue;

        /// <inheritdoc />
        public IDisposable OnChange(Action<FurionBearerOptions, string?> listener) => NullDisposable.Instance;

        /// <inheritdoc />
        public FurionBearerOptions CurrentValue { get; }

        /// <summary>
        /// 什么都不做的空释放器单例
        /// </summary>
        /// <remarks>
        /// Dispose 为空实现，OnChange 不真注册监听时返回它。
        /// </remarks>
        private sealed class NullDisposable : IDisposable
        {
            /// <summary>
            /// 共享实例
            /// </summary>
            public static readonly NullDisposable Instance = new();

            /// <inheritdoc />
            public void Dispose()
            {
            }
        }
    }
}
