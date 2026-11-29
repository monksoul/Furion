// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Furion.Tests;

/// <summary>
/// 登录契约测试
/// </summary>
/// <remarks>
/// 登录结果只携带原生主体与令牌对，HTTP 响应体是独立公开类型，序列化字段与前端既有解析逐字一致。
/// 插件认证方式的登录、回调与跳转由原生认证服务驱动，失败语义沿用统一错误码。
/// </remarks>
public sealed class AuthenticationContractTests
{
    /// <summary>
    /// 最小身份插件标识
    /// </summary>
    private const string MinimalPluginId = "acme-minimal-identity";

    /// <summary>
    /// 验证登录结果只携带主体与令牌对，响应体保留既有 wire 形状
    /// </summary>
    /// <remarks>
    /// 主体类型必须是原生 ClaimsPrincipal，响应体 JSON 只含 tokens、username、displayName 与 roles 四个字段。
    /// 令牌对按 camelCase 展开，额外字段只允许既有到期时刻。
    /// 响应体不得出现 principal，流程结果与 wire 契约必须隔离。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoginResponse_CarriesPrincipalAndBodyPreservesWireShape(CancellationToken cancellationToken)
    {
        _ = cancellationToken;

        var loginType = typeof(FurionLoginResult);
        await Assert.That(loginType.IsSealed).IsTrue();

        var loginProperties = loginType.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        await Assert.That(loginProperties.Select(static property => property.Name)).IsEquivalentTo(["Principal", "Tokens"]);
        var principalProperty = (await Assert.That(loginType.GetProperty("Principal")).IsNotNull())!;
        await Assert.That(principalProperty.PropertyType).IsEqualTo(typeof(ClaimsPrincipal));
        await Assert.That(loginType.GetProperty("Tokens")!.PropertyType).IsEqualTo(typeof(FurionTokenPair));
        foreach (var property in loginProperties)
        {
            await Assert.That(property.GetSetMethod(nonPublic: true)).IsNull()
                .Because($"FurionLoginResult.{property.Name} must be get-only so the login result cannot be rebuilt after validation.");
        }

        var loginConstructor = (await Assert.That(loginType.GetConstructor([typeof(ClaimsPrincipal), typeof(FurionTokenPair)])).IsNotNull())!;
        var tokens = new FurionTokenPair("access-token", "refresh-token", DateTimeOffset.UtcNow.AddHours(1));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "user")], "furion"));
        await Assert.That(InvokeConstructor(loginConstructor, [null!, tokens])).IsTypeOf<ArgumentNullException>();
        await Assert.That(InvokeConstructor(loginConstructor, [principal, null!])).IsTypeOf<ArgumentNullException>();
        await Assert.That(InvokeConstructor(loginConstructor, [new ClaimsPrincipal(new ClaimsIdentity()), tokens])).IsTypeOf<ArgumentException>();
        var login = loginConstructor.Invoke([principal, tokens]);
        await Assert.That(loginType.GetProperty("Principal")!.GetValue(login)).IsSameReferenceAs(principal);
        await Assert.That(loginType.GetProperty("Tokens")!.GetValue(login)).IsSameReferenceAs(tokens);

        var bodyType = loginType.Assembly.GetType("Furion.Web.Authentication.FurionLoginResponse", throwOnError: false);
        await Assert.That(bodyType).IsNotNull()
            .Because("The HTTP login body must be a separate public DTO so response metadata and OpenAPI keep a describable schema.");
        await Assert.That(bodyType!.IsPublic).IsTrue();
        await Assert.That(bodyType.IsSealed).IsTrue();
        await Assert.That(bodyType.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name))
            .IsEquivalentTo(["Tokens", "Username", "DisplayName", "Roles"]);
        foreach (var property in bodyType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            await Assert.That(property.GetSetMethod(nonPublic: true)).IsNull()
                .Because($"FurionLoginResponse.{property.Name} must be get-only so the wire body cannot be rebuilt after validation.");
        }

        var bodyConstructor = (await Assert.That(bodyType.GetConstructor([typeof(FurionTokenPair), typeof(string), typeof(string), typeof(IReadOnlyList<string>)])).IsNotNull())!;
        var body = bodyConstructor.Invoke([tokens, "user", "display", (IReadOnlyList<string>)new[] { "admin" }]);
        var json = JsonSerializer.Serialize(body, FurionJsonSerializer.PlatformOptions);
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.EnumerateObject().Select(static property => property.Name))
            .IsEquivalentTo(["tokens", "username", "displayName", "roles"])
            .Because("The login wire body fields are a frontend contract and must not change.");
        await Assert.That(document.RootElement.GetProperty("username").GetString()).IsEqualTo("user");
        await Assert.That(document.RootElement.GetProperty("displayName").GetString()).IsEqualTo("display");
        await Assert.That(document.RootElement.GetProperty("roles").EnumerateArray().Select(static value => value.GetString()!))
            .IsEquivalentTo(["admin"]);
        await Assert.That(document.RootElement.GetProperty("tokens").EnumerateObject().Select(static property => property.Name))
            .IsEquivalentTo(["accessToken", "refreshToken", "accessTokenExpiresAtUtc", "refreshTokenExpiresAtUtc"]);
        await Assert.That(json).DoesNotContain("principal")
            .Because("The flow result principal must never leak into the HTTP wire body.");
        await Assert.That(json).DoesNotContain("$type");
    }

    /// <summary>
    /// 验证插件认证方式的登录经原生认证服务驱动
    /// </summary>
    /// <remarks>
    /// 宿主把 IAuthenticationService 换成计数装饰器后安装最小身份插件并登录。
    /// 登录成功时必须记录到一次针对插件认证方式原生方案的认证调用，处理器类型必须是插件认证处理器。
    /// 装饰器不委派而直接返回无结果时登录必须失败关闭，入口绕过原生认证服务就会登录成功。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Scheme_IsDrivenByNativeAuthenticationService(CancellationToken cancellationToken)
    {
        var recorder = new AuthenticationServiceRecorder();
        using var host = TestHelpers.CreateApp(configureServices: services => ReplaceAuthenticationService(services, recorder));
        await using var package = await TestHelpers.PackStagingAsync(MinimalPluginId, cancellationToken: cancellationToken);
        await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
        await host.StartAsync("http://127.0.0.1:0", cancellationToken);

        var scheme = await host.App.Services.GetRequiredService<IAuthenticationSchemeProvider>()
            .GetSchemeAsync(FurionDefaults.ProviderAuthenticationScheme);
        await Assert.That(scheme).IsNotNull()
            .Because("The provider login scheme must be registered as a native authentication scheme.");
        await Assert.That(scheme!.HandlerType).IsEqualTo(typeof(FurionProviderAuthenticationHandler));

        using var handlerScope = host.App.Services.CreateScope();
        var handler = await handlerScope.ServiceProvider.GetRequiredService<IAuthenticationHandlerProvider>()
            .GetHandlerAsync(new DefaultHttpContext { RequestServices = handlerScope.ServiceProvider }, FurionDefaults.ProviderAuthenticationScheme);
        await Assert.That(handler).IsTypeOf<FurionProviderAuthenticationHandler>();

        using (var client = CreateClient(host))
        {
            using var login = await client.PostAsync(
                $"/furion/auth/{MinimalPluginId}/login",
                JsonBody("{\"username\":\"minimal\",\"password\":\"minimal\"}"),
                cancellationToken);
            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }

        await Assert.That(recorder.AuthenticateSchemes).Contains(FurionDefaults.ProviderAuthenticationScheme)
            .Because("The login endpoint must drive the provider scheme through IAuthenticationService instead of calling the plugin scheme directly.");

        var blockingRecorder = new AuthenticationServiceRecorder { BlockDelegation = true };
        using var blockedHost = TestHelpers.CreateApp(configureServices: services => ReplaceAuthenticationService(services, blockingRecorder));
        await using var blockedPackage = await TestHelpers.PackStagingAsync(MinimalPluginId, cancellationToken: cancellationToken);
        await Assert.That(await blockedHost.Registry.TryInstallBundledAsync(blockedPackage, cancellationToken)).IsTrue();
        await blockedHost.StartAsync("http://127.0.0.1:0", cancellationToken);

        using (var blockedClient = CreateClient(blockedHost))
        {
            using var blockedLogin = await blockedClient.PostAsync(
                $"/furion/auth/{MinimalPluginId}/login",
                JsonBody("{\"username\":\"minimal\",\"password\":\"minimal\"}"),
                cancellationToken);
            await Assert.That(blockedLogin.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized)
                .Because("A native authentication service that returns no result must make login fail closed; a successful login proves the endpoint bypasses IAuthenticationService.");
            await Assert.That(await blockedLogin.Content.ReadAsStringAsync(cancellationToken))
                .Contains(FurionAuthenticationErrorCodes.InvalidCredentials);
        }

        await Assert.That(blockingRecorder.AuthenticateSchemes).Contains(FurionDefaults.ProviderAuthenticationScheme);
    }

    /// <summary>
    /// 验证插件认证方式登录的失败语义不变
    /// </summary>
    /// <remarks>
    /// 未安装的认证方式回 404 与认证方式不存在错误码。
    /// 请求体非法回 400 与请求非法错误码。
    /// 凭据无效回 401 与凭据无效错误码。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProviderLogin_FailureSemantics_StayUnchanged(CancellationToken cancellationToken)
    {
        var recorder = new AuthenticationServiceRecorder();
        using var host = TestHelpers.CreateApp(configureServices: services => ReplaceAuthenticationService(services, recorder));
        await using var package = await TestHelpers.PackStagingAsync(MinimalPluginId, cancellationToken: cancellationToken);
        await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
        await host.StartAsync("http://127.0.0.1:0", cancellationToken);

        using var client = CreateClient(host);

        using var unknown = await client.PostAsync(
            "/furion/auth/not-installed/login",
            JsonBody("{}"),
            cancellationToken);
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(await unknown.Content.ReadAsStringAsync(cancellationToken))
            .Contains(FurionAuthenticationErrorCodes.ProviderNotFound);

        using var malformed = await client.PostAsync(
            $"/furion/auth/{MinimalPluginId}/login",
            JsonBody("{not-json"),
            cancellationToken);
        await Assert.That(malformed.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await malformed.Content.ReadAsStringAsync(cancellationToken))
            .Contains(FurionAuthenticationErrorCodes.InvalidRequest);

        using var invalidCredentials = await client.PostAsync(
            $"/furion/auth/{MinimalPluginId}/login",
            JsonBody("{\"username\":\"minimal\",\"password\":\"wrong\"}"),
            cancellationToken);
        await Assert.That(invalidCredentials.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await invalidCredentials.Content.ReadAsStringAsync(cancellationToken))
            .Contains(FurionAuthenticationErrorCodes.InvalidCredentials);
        await Assert.That(recorder.AuthenticateSchemes).Contains(FurionDefaults.ProviderAuthenticationScheme);
    }

    /// <summary>
    /// 用计数装饰器替换原生认证服务
    /// </summary>
    /// <remarks>
    /// 装饰器记录认证调用的方案名，按记录器设置决定是否委派给真实认证服务。
    /// 真实认证服务由请求作用域里的注册构造，计数不改变认证行为。
    /// </remarks>
    /// <param name="services">服务注册表</param>
    /// <param name="recorder">计数记录器</param>
    private static void ReplaceAuthenticationService(IServiceCollection services, AuthenticationServiceRecorder recorder)
    {
        services.RemoveAll<IAuthenticationService>();
        services.AddScoped<IAuthenticationService>(provider => new RecordingAuthenticationService(
            ActivatorUtilities.CreateInstance<AuthenticationService>(provider),
            recorder));
    }

    /// <summary>
    /// 构造指向测试宿主监听地址的 HTTP 客户端
    /// </summary>
    /// <param name="host">测试宿主</param>
    /// <returns>不自动跟随跳转的 HTTP 客户端</returns>
    private static HttpClient CreateClient(TestHelpers.FurionTestApp host)
        => new(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)),
        };

    /// <summary>
    /// 构造 JSON 请求体
    /// </summary>
    /// <param name="json">JSON 文本</param>
    /// <returns>JSON 请求内容</returns>
    private static StringContent JsonBody(string json) => new(json, Encoding.UTF8, "application/json");

    /// <summary>
    /// 反射调用构造函数并还原内部异常
    /// </summary>
    /// <param name="constructor">目标构造函数</param>
    /// <param name="arguments">构造参数</param>
    /// <returns>内部异常，构造成功时为空</returns>
    private static Exception? InvokeConstructor(ConstructorInfo constructor, object?[] arguments)
    {
        try
        {
            _ = constructor.Invoke(arguments);
            return null;
        }
        catch (TargetInvocationException exception)
        {
            return exception.InnerException;
        }
    }

    /// <summary>
    /// 记录原生认证服务调用的记录器
    /// </summary>
    /// <remarks>
    /// 记录认证调用拿到的方案名，供断言确认入口是否经原生认证服务驱动。
    /// 可要求装饰器不委派真实认证服务，用于证明入口不会绕过原生认证服务。
    /// </remarks>
    private sealed class AuthenticationServiceRecorder
    {
        /// <summary>
        /// 记录写入的同步锁
        /// </summary>
        private readonly Lock _sync = new();

        /// <summary>
        /// 认证调用的方案名清单
        /// </summary>
        private readonly List<string?> _authenticateSchemes = [];

        /// <summary>
        /// 是否阻止委派真实认证服务
        /// </summary>
        public bool BlockDelegation { get; init; }

        /// <summary>
        /// 目前记录到的认证调用方案名
        /// </summary>
        public string?[] AuthenticateSchemes
        {
            get
            {
                lock (_sync)
                {
                    return [.. _authenticateSchemes];
                }
            }
        }

        /// <summary>
        /// 记录一次认证调用
        /// </summary>
        /// <param name="scheme">认证方案名</param>
        public void RecordAuthenticate(string? scheme)
        {
            lock (_sync)
            {
                _authenticateSchemes.Add(scheme);
            }
        }
    }

    /// <summary>
    /// 计数原生认证服务装饰器
    /// </summary>
    /// <remarks>
    /// 认证调用先记入记录器，再按记录器设置决定委派真实认证服务还是返回无结果。
    /// 其余认证动作原样委派，登录链路的行为只由认证方法决定。
    /// </remarks>
    /// <param name="inner">真实认证服务</param>
    /// <param name="recorder">计数记录器</param>
    private sealed class RecordingAuthenticationService(IAuthenticationService inner, AuthenticationServiceRecorder recorder) : IAuthenticationService
    {
        /// <inheritdoc />
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            recorder.RecordAuthenticate(scheme);
            return recorder.BlockDelegation
                ? Task.FromResult(AuthenticateResult.NoResult())
                : inner.AuthenticateAsync(context, scheme);
        }

        /// <inheritdoc />
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => inner.ChallengeAsync(context, scheme, properties);

        /// <inheritdoc />
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => inner.ForbidAsync(context, scheme, properties);

        /// <inheritdoc />
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
            => inner.SignInAsync(context, scheme, principal, properties);

        /// <inheritdoc />
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => inner.SignOutAsync(context, scheme, properties);
    }
}
