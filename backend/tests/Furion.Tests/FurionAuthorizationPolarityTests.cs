// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.Loader;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 宿主后备策略下的授权极性测试
/// </summary>
/// <remarks>
/// 宿主配置后备策略后，未标注的插件端点需登录，显式匿名端点放行。
/// 大脑认证入口的匿名端点必须逐项标注 <c>[AllowAnonymous]</c>。
/// </remarks>
public sealed class FurionAuthorizationPolarityTests
{
    /// <summary>
    /// 验证未标注端点未登录回 401 而匿名端点回 200
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FallbackPolicy_UnannotatedEndpoint_RequiresLogin_AndAllowAnonymousEndpointStaysOpen(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var (started, baseUrl, context) = await StartWithPluginAsync(directory);
            app = started;
            loadContext = context;
            using var client = new HttpClient();

            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            var openStatus = HttpStatusCode.NotFound;
            while (DateTimeOffset.UtcNow < deadline)
            {
                using var probe = await client.GetAsync(baseUrl + "/furion/auth-polarity/Open/Index", cancellationToken);
                openStatus = probe.StatusCode;
                if (openStatus == HttpStatusCode.OK)
                {
                    await Assert.That(await probe.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("open");
                    break;
                }

                if (openStatus != HttpStatusCode.NotFound)
                {
                    break;
                }

                await Task.Delay(100, cancellationToken);
            }

            await Assert.That(openStatus).IsEqualTo(HttpStatusCode.OK);

            using var secure = await client.GetAsync(baseUrl + "/furion/auth-polarity/Secure/Index", cancellationToken);
            await Assert.That(secure.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证宿主授权拒绝处理器仍处理宿主端点且插件端点用问题信封
    /// </summary>
    /// <remarks>
    /// 插件端点用大脑统一问题信封，宿主端点沿用宿主自己的 401/403 处理，互不覆盖。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostAuthorizationResultHandler_IsPreserved(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var hostHandler = new HostAuthorizationResultHandler();
            var (started, baseUrl, context) = await StartWithPluginAsync(directory, gate: new FixedBearerGate(), hostHandler: hostHandler);
            app = started;
            loadContext = context;
            using var client = new HttpClient();

            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            var pluginStatus = HttpStatusCode.NotFound;
            while (DateTimeOffset.UtcNow < deadline)
            {
                using var probeRequest = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/furion/auth-polarity/Open/Index");
                probeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", FixedBearerGate.ValidToken);
                using var probe = await client.SendAsync(probeRequest, cancellationToken);
                pluginStatus = probe.StatusCode;
                if (pluginStatus != HttpStatusCode.NotFound)
                {
                    break;
                }

                await Task.Delay(100, cancellationToken);
            }

            using var host = await client.GetAsync(baseUrl + "/host-secure", cancellationToken);
            await Assert.That(host.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
            await Assert.That(await host.Content.ReadAsStringAsync(cancellationToken)).Contains("host-forbidden")
                .Because("the host-provided authorization result handler must keep answering host endpoints.");

            using var pluginRequest = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/furion/auth-polarity/Permission/Index");
            pluginRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", FixedBearerGate.ValidToken);
            using var plugin = await client.SendAsync(pluginRequest, cancellationToken);
            var pluginBody = await plugin.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(plugin.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
            await Assert.That(pluginBody).Contains(FurionAuthenticationErrorCodes.Forbidden)
                .Because($"plugin endpoints keep the brain problem envelope. status={(int)plugin.StatusCode} body='{pluginBody}'");
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证大脑自有端点的 403 也写统一问题信封
    /// </summary>
    /// <remarks>
    /// 请求租户与令牌租户不一致时授权失败。
    /// 响应必须是带 <c>authentication.forbidden</c> 的问题信封。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BrainEndpoint_TenantMismatch_ReturnsProblemJson(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var (started, baseUrl, context) = await StartWithPluginAsync(
                directory,
                gate: new TenantMismatchGate(),
                tenant: new StubTenantResolver("tenant-b"));
            app = started;
            loadContext = context;
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/furion/auth/me");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "any-token");

            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
            await Assert.That(body).Contains(FurionAuthenticationErrorCodes.Forbidden)
                .Because($"brain endpoints must answer authorization denials with the problem envelope. body='{body}'");
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 租户不一致的认证守门替身
    /// </summary>
    private sealed class TenantMismatchGate : IFurionAuthenticationGate
    {
        /// <inheritdoc />
        public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
            => Task.FromResult<ClaimsPrincipal?>(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(FurionDefaults.TenantClaimType, "tenant-a")], "FurionBearer")));

        /// <inheritdoc />
        public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }

    /// <summary>
    /// 固定租户解析器替身
    /// </summary>
    /// <param name="tenantId">租户标识</param>
    private sealed class StubTenantResolver(string tenantId) : IFurionTenantResolver
    {
        /// <inheritdoc />
        public ValueTask<FurionTenantIdentity?> ResolveAsync(FurionTenantResolveContext context, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<FurionTenantIdentity?>(new FurionTenantIdentity(tenantId));
    }

    /// <summary>
    /// 宿主自定义的授权拒绝处理器
    /// </summary>
    private sealed class HostAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
    {
        /// <inheritdoc />
        public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/plain";
            await context.Response.WriteAsync($"host-forbidden forbidden={authorizeResult.Forbidden} challenged={authorizeResult.Challenged}");
        }
    }

    /// <summary>
    /// 验证裸 <c>[Authorize]</c> 端点有效令牌放行，其余回 401
    /// </summary>
    /// <remarks>
    /// 裸 <c>[Authorize]</c> 端点由 <c>FurionBearer</c> 方案认证。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BareAuthorize_WithValidBearerToken_Succeeds_AndAnonymousChallenges401(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var gate = new FixedBearerGate();
            var (started, baseUrl, context) = await StartWithPluginAsync(directory, null, gate);
            app = started;
            loadContext = context;
            var authentication = app.Services.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
            await Assert.That(authentication.DefaultScheme).IsNull();
            using var client = new HttpClient();
            var url = baseUrl + "/furion/auth-polarity/bare/Index";

            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            while (DateTimeOffset.UtcNow < deadline)
            {
                using var probe = await client.GetAsync(url, cancellationToken);
                if (probe.StatusCode != HttpStatusCode.NotFound)
                {
                    break;
                }

                await Task.Delay(100, cancellationToken);
            }

            using (var authenticated = new HttpRequestMessage(HttpMethod.Get, url))
            {
                authenticated.Headers.Authorization = new AuthenticationHeaderValue("Bearer", FixedBearerGate.ValidToken);
                using var response = await client.SendAsync(authenticated, cancellationToken);
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("bare");
            }

            using (var anonymous = await client.GetAsync(url, cancellationToken))
            {
                await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            }

            using (var rejected = new HttpRequestMessage(HttpMethod.Get, url))
            {
                rejected.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "bad");
                using var response = await client.SendAsync(rejected, cancellationToken);
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            }

            await Assert.That(gate.ValidateCalls).IsEqualTo(2);
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证裸 <c>[Authorize]</c> 端点同样执行租户一致性校验
    /// </summary>
    /// <remarks>
    /// 裸 <c>[Authorize]</c> 归一为 <c>Furion</c> 策略后，请求租户与令牌租户不一致必须回 403 问题信封。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BareAuthorize_TenantMismatch_ReturnsProblemJson(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var (started, baseUrl, context) = await StartWithPluginAsync(
                directory,
                gate: new TenantMismatchGate(),
                tenant: new StubTenantResolver("tenant-b"));
            app = started;
            loadContext = context;
            using var client = new HttpClient();
            var url = baseUrl + "/furion/auth-polarity/bare/Index";

            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            var status = HttpStatusCode.NotFound;
            var body = string.Empty;
            while (DateTimeOffset.UtcNow < deadline)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "any-token");
                using var response = await client.SendAsync(request, cancellationToken);
                status = response.StatusCode;
                body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (status != HttpStatusCode.NotFound)
                {
                    break;
                }

                await Task.Delay(100, cancellationToken);
            }

            await Assert.That(status).IsEqualTo(HttpStatusCode.Forbidden);
            await Assert.That(body).Contains(FurionAuthenticationErrorCodes.Forbidden);
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 固定令牌守门替身，只把约定令牌判为有效
    /// </summary>
    private sealed class FixedBearerGate : IFurionAuthenticationGate
    {
        /// <summary>
        /// 约定的有效令牌
        /// </summary>
        public const string ValidToken = "good";

        /// <summary>
        /// 校验调用次数
        /// </summary>
        public int ValidateCalls { get; private set; }

        /// <inheritdoc />
        public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
        {
            ValidateCalls++;
            var principal = string.Equals(token, ValidToken, StringComparison.Ordinal)
                ? new ClaimsPrincipal(new ClaimsIdentity("FurionBearer"))
                : null;
            return Task.FromResult(principal);
        }

        /// <inheritdoc />
        public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default)
            => Task.FromResult(false);
    }

    /// <summary>
    /// 验证后备策略下静态资源匿名可达而未标注端点仍受保护
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FallbackPolicy_StaticFrontendsStayAnonymous_AndUnannotatedEndpointStaysProtected(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var adminRoot = Path.Combine(directory, "admin-frontend");
            Directory.CreateDirectory(Path.Combine(adminRoot, "wwwroot", "assets"));
            await File.WriteAllTextAsync(Path.Combine(adminRoot, "wwwroot", "index.html"), "<html>admin</html>", cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(adminRoot, "wwwroot", "assets", "app.js"), "console.log('admin');", cancellationToken);

            var adminMount = new FurionPluginRecord
            {
                PluginId = "polarity-admin",
                Manifest = new FurionPluginManifest
                {
                    Id = "polarity-admin",
                    Name = "polarity-admin",
                    Version = "1.0.0",
                    MountAt = FurionPluginMountSlot.Admin,
                    Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", CachePolicy = FurionPluginFrontend.NoStoreCachePolicy }
                },
                State = FurionPluginState.Enabled,
                InstallPath = adminRoot,
                InstalledAtUtc = DateTimeOffset.UtcNow
            };

            var (started, baseUrl, context) = await StartWithPluginAsync(directory, adminMount);
            app = started;
            loadContext = context;
            using var client = new HttpClient();

            using var root = await client.GetAsync(baseUrl + "/furion/", cancellationToken);
            await Assert.That(root.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await root.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("<html><base href=\"/furion/\">admin</html>");
            await Assert.That(root.Headers.CacheControl?.NoStore).IsTrue();
            await Assert.That(root.Headers.CacheControl?.NoCache).IsTrue();

            using var entry = await client.GetAsync(baseUrl + "/furion/index.html", cancellationToken);
            await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(entry.Headers.CacheControl?.NoStore).IsTrue();

            using var asset = await client.GetAsync(baseUrl + "/furion/assets/app.js", cancellationToken);
            await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await asset.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("console.log('admin');");
            await Assert.That(asset.Headers.CacheControl?.NoStore).IsTrue();

            using var secure = await client.GetAsync(baseUrl + "/furion/auth-polarity/Secure/Index", cancellationToken);
            await Assert.That(secure.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            using var open = await client.GetAsync(baseUrl + "/furion/auth-polarity/Open/Index", cancellationToken);
            await Assert.That(open.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证管理台前端未声明 <c>no-store</c> 时入口按默认策略不缓存页面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AdminMountFrontend_WithoutNoStoreDeclaration_UsesDefaultHtmlCacheHeader(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var adminRoot = Path.Combine(directory, "admin-frontend-default");
            Directory.CreateDirectory(Path.Combine(adminRoot, "wwwroot"));
            await File.WriteAllTextAsync(Path.Combine(adminRoot, "wwwroot", "index.html"), "<html>admin-default</html>", cancellationToken);

            var adminMount = new FurionPluginRecord
            {
                PluginId = "polarity-admin-default",
                Manifest = new FurionPluginManifest
                {
                    Id = "polarity-admin-default",
                    Name = "polarity-admin-default",
                    Version = "1.0.0",
                    MountAt = FurionPluginMountSlot.Admin,
                    Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
                },
                State = FurionPluginState.Enabled,
                InstallPath = adminRoot,
                InstalledAtUtc = DateTimeOffset.UtcNow
            };

            var (started, baseUrl, context) = await StartWithPluginAsync(directory, adminMount);
            app = started;
            loadContext = context;
            using var client = new HttpClient();

            using var root = await client.GetAsync(baseUrl + "/furion/", cancellationToken);
            await Assert.That(root.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(root.Headers.CacheControl?.NoCache).IsTrue();
            await Assert.That(root.Headers.CacheControl?.NoStore ?? false).IsFalse();
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证大脑入口匿名端点逐项标注 <c>[AllowAnonymous]</c>
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BrainOwnedAuthenticationEntry_AnonymousEndpoints_AreExplicitlyAllowAnonymous(CancellationToken cancellationToken)
    {
        var builder = BuildHostBuilder();
        var app = builder.Build();
        app.UseFurion();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            var endpoints = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(static source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Where(static endpoint => endpoint.RoutePattern.RawText?.TrimStart('/').StartsWith("furion/auth", StringComparison.Ordinal) is true)
                .Select(static endpoint => (Template: endpoint.RoutePattern.RawText!.TrimStart('/'), Metadata: endpoint.Metadata))
                .ToList();

            var expected = new Dictionary<string, bool>(StringComparer.Ordinal)
            {
                ["furion/auth/{provider}/login"] = true,
                ["furion/auth/{provider}/refresh"] = true,
                ["furion/auth/providers"] = true,
                ["furion/auth/{provider}/challenge"] = true,
                ["furion/auth/{provider}/callback"] = true,
                ["furion/auth/{provider}/exchange"] = true,
                ["furion/auth/me"] = false,
                ["furion/auth/{provider}/logout"] = false
            };

            await Assert.That(endpoints).Count().IsEqualTo(expected.Count);
            foreach (var (template, metadata) in endpoints)
            {
                var found = expected.TryGetValue(template, out var anonymous);
                await Assert.That(found).IsTrue().Because($"Unexpected brain auth endpoint '{template}'.");
                if (anonymous)
                {
                    await Assert.That(metadata.GetMetadata<IAllowAnonymous>()).IsNotNull();
                }
                else
                {
                    await Assert.That(metadata.GetMetadata<IAuthorizeData>()).IsNotNull().Because($"Protected brain auth endpoint '{template}' lacks an authorization requirement.");
                }
            }
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 启动装配后备策略的宿主并装载极性插件
    /// </summary>
    /// <param name="directory">插件安装目录</param>
    /// <param name="adminMount">活跃管理控制台槽位记录，为空表示无管理控制台</param>
    /// <param name="gate">认证守门替身，空时不注册守门</param>
    /// <param name="hostHandler">宿主预注册的授权拒绝处理器，空表示不注册</param>
    /// <param name="tenant">请求租户解析器替身，空表示不注册</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用、基地址与插件装载上下文</returns>
    private static async Task<(WebApplication App, string BaseUrl, AssemblyLoadContext LoadContext)> StartWithPluginAsync(string directory, FurionPluginRecord? adminMount = null, IFurionAuthenticationGate? gate = null, IAuthorizationMiddlewareResultHandler? hostHandler = null, IFurionTenantResolver? tenant = null, CancellationToken cancellationToken = default)
    {
        var builder = BuildHostBuilder(adminMount, gate, hostHandler, tenant);
        var app = builder.Build();
        app.UseFurion();
        app.MapGet("/host-secure", static () => "host").RequireAuthorization();

        Directory.CreateDirectory(Path.Combine(directory, "snippets"));
        File.WriteAllText(Path.Combine(directory, "snippets", "AuthControllers.cs"), AuthControllersSource);
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
        var entry = FurionTestPluginCompiler.Compile(directory, "auth-polarity", ["snippets/**"]);
        var assemblyPath = Path.Combine(directory, entry);
        var context = new FurionPluginLoadContext("auth-polarity", assemblyPath);
        var assembly = context.LoadFromAssemblyPath(assemblyPath);
        FurionApplicationParts.Add(app.Services, assembly);

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return (app, app.Urls.First(), context);
    }

    /// <summary>
    /// 构建接入大脑并装配后备策略的宿主构建器
    /// </summary>
    /// <param name="adminMount">活跃管理控制台槽位记录，为空表示无管理控制台</param>
    /// <param name="gate">认证守门替身，空时不注册守门</param>
    /// <param name="hostHandler">宿主预注册的授权拒绝处理器，空表示不注册</param>
    /// <param name="tenant">请求租户解析器替身，空表示不注册</param>
    /// <returns>宿主构建器</returns>
    private static WebApplicationBuilder BuildHostBuilder(FurionPluginRecord? adminMount = null, IFurionAuthenticationGate? gate = null, IAuthorizationMiddlewareResultHandler? hostHandler = null, IFurionTenantResolver? tenant = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry { AdminMount = adminMount });
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        if (gate is not null)
        {
            builder.Services.AddSingleton(gate);
        }

        if (hostHandler is not null)
        {
            builder.Services.AddSingleton(hostHandler);
        }

        if (tenant is not null)
        {
            builder.Services.AddSingleton(tenant);
        }

        builder.AddFurion();
        builder.Services.AddAuthorization(options => options.FallbackPolicy = options.GetPolicy(FurionDefaults.FurionPolicyName));
        return builder;
    }

    /// <summary>
    /// 授权极性插件源码
    /// </summary>
    private const string AuthControllersSource = """
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;
using Furion.Web.Authentication;

namespace AuthPolarityPlugin;

/// <summary>
/// 未标注授权的控制器
/// </summary>
public sealed class SecureController : Controller
{
    /// <summary>
    /// 默认受后备策略保护的动作
    /// </summary>
    /// <returns>固定文本</returns>
    [HttpGet]
    public IActionResult Index() => Content("secure");
}

/// <summary>
/// 显式匿名放行的控制器
/// </summary>
[AllowAnonymous]
public sealed class OpenController : Controller
{
    /// <summary>
    /// 显式匿名放行的动作
    /// </summary>
    /// <returns>固定文本</returns>
    [HttpGet]
    public IActionResult Index() => Content("open");
}

/// <summary>
/// 需要权限的控制器
/// </summary>
[FurionPermission("demo.read")]
[Route("permission")]
public sealed class PermissionController : Controller
{
    /// <summary>
    /// 需要权限的动作
    /// </summary>
    /// <returns>固定文本</returns>
    [HttpGet("Index")]
    public IActionResult Index() => Content("permission");
}

/// <summary>
/// 只写裸 [Authorize] 的控制器
/// </summary>
[Authorize]
[Route("bare")]
public sealed class BareController : Controller
{
    /// <summary>
    /// 只写裸 [Authorize] 的动作
    /// </summary>
    /// <returns>固定文本</returns>
    [HttpGet("Index")]
    public IActionResult Index() => Content("bare");
}
""";
}
