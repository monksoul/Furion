// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using System.Net;
using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 插件受控装配管道集成测试
/// </summary>
/// <remarks>
/// 插件装配的端点自动归入插件公开前缀。
/// 端点不会落到宿主根路径。
/// </remarks>
public sealed class FurionPluginModulePipelineTests
{
    /// <summary>
    /// 验证相对与绝对路由模板都自动加插件前缀且不挂宿主根路径
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Endpoints_RelativeAndAbsoluteTemplates_ArePrefixedAndNeverMountedAtRoot(CancellationToken cancellationToken)
    {
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var acme = pipeline("acme");
            acme.MapGet("hello", () => "acme-hello");
            acme.MapGet("/abs", () => "acme-abs");
        });

        using var client = new HttpClient();
        await Assert.That(await client.GetStringAsync(host.BaseUrl + "/furion/acme/hello", cancellationToken)).IsEqualTo("acme-hello");
        await Assert.That(await client.GetStringAsync(host.BaseUrl + "/furion/acme/abs", cancellationToken)).IsEqualTo("acme-abs");
        await Assert.That((await client.GetAsync(host.BaseUrl + "/hello", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await client.GetAsync(host.BaseUrl + "/abs", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// 验证插件中间件只在插件公开前缀下生效，宿主与其他前缀不受影响
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Middleware_RunsOnlyUnderPluginPrefix(CancellationToken cancellationToken)
    {
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var acme = pipeline("acme");
            acme.Use(async (HttpContext context, RequestDelegate next) =>
            {
                context.Response.Headers["X-Acme"] = "1";
                context.Response.Headers["X-Acme-Path"] = context.Request.Path.Value;
                await next(context);
            });
            acme.MapGet("ping", () => "pong");
        });

        using var client = new HttpClient();
        var matched = await client.GetAsync(host.BaseUrl + "/furion/acme/ping", cancellationToken);
        await Assert.That(matched.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(matched.Headers.GetValues("X-Acme").Single()).IsEqualTo("1");

        var missing = await client.GetAsync(host.BaseUrl + "/furion/acme/missing", cancellationToken);
        await Assert.That(missing.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(missing.Headers.Contains("X-Acme")).IsTrue();
        await Assert.That(missing.Headers.GetValues("X-Acme-Path").Single()).IsEqualTo("/missing");

        var root = await client.GetAsync(host.BaseUrl + "/host-root", cancellationToken);
        await Assert.That(root.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(root.Headers.Contains("X-Acme")).IsFalse();

        var outside = await client.GetAsync(host.BaseUrl + "/outside", cancellationToken);
        await Assert.That(outside.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(outside.Headers.Contains("X-Acme")).IsFalse();
    }

    /// <summary>
    /// 未命中端点的插件前缀请求同样受限在插件服务面
    /// </summary>
    /// <remarks>
    /// 插件中间件按路径前缀选中，端点元数据只有命中端点时才有。
    /// 两种请求都必须拿到插件受限视图，否则插件中间件能解析到宿主管理面服务，隔离在边界处断开。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Middleware_OnNonEndpointPluginPath_UsesPluginServiceScope(CancellationToken cancellationToken)
    {
        var usedPluginScope = false;
        var couldResolveAdministration = true;

        await using var host = await StartHostAsync(null, pipeline =>
        {
            var acme = pipeline("acme");
            acme.Use(async (HttpContext context, RequestDelegate next) =>
            {
                usedPluginScope = context.RequestServices is FurionPluginServiceScope;
                couldResolveAdministration = context.RequestServices.GetService(typeof(IFurionPluginRegistry)) is not null;
                await next(context);
            });
            acme.MapGet("ping", () => "pong");
        });

        using var client = new HttpClient();
        var response = await client.GetAsync(host.BaseUrl + "/furion/acme/missing", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(usedPluginScope).IsTrue().Because("A request under a plugin prefix without a matching endpoint must get the plugin-scoped service surface.");
        await Assert.That(couldResolveAdministration).IsFalse().Because("The plugin-scoped service surface must not resolve the host plugin administration surface.");
    }

    /// <summary>
    /// 验证根槽插件中间件不包裹宿主端点
    /// </summary>
    /// <remarks>
    /// 根槽前缀为空串，只包裹归属该插件的端点。
    /// 宿主端点由宿主自己的管道处理。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Middleware_RootSlot_DoesNotExecuteForHostPaths(CancellationToken cancellationToken)
    {
        var rootRan = false;
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var root = pipeline("root-ui");
            root.Use(async (HttpContext context, RequestDelegate next) =>
            {
                rootRan = true;
                context.Response.Headers["X-Root"] = "1";
                await next(context);
            });
        }, FurionPluginMountSlot.Root);

        using var client = new HttpClient();
        var rootPath = await client.GetAsync(host.BaseUrl + "/host-root", cancellationToken);
        await Assert.That(rootPath.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(rootPath.Headers.TryGetValues("X-Root", out _)).IsFalse();
        await Assert.That(rootRan).IsFalse().Because("a root-slot plugin must not wrap host endpoints.");
    }

    /// <summary>
    /// 验证根槽中间件不进入平台保留路径
    /// </summary>
    /// <remarks>
    /// 统一前缀、接口前缀与固定进程前缀属于平台端点，根槽中间件跨过去会遮蔽大脑与管理面。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Middleware_RootSlot_DoesNotRunOnReservedPaths(CancellationToken cancellationToken)
    {
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var root = pipeline("root-ui");
            root.Use(async (HttpContext context, RequestDelegate next) =>
            {
                context.Response.Headers["X-Root"] = "1";
                await next(context);
            });
        }, FurionPluginMountSlot.Root);

        using var client = new HttpClient();
        var auth = await client.GetAsync(host.BaseUrl + "/furion/auth/providers", cancellationToken);
        await Assert.That(auth.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(auth.Headers.Contains("X-Root")).IsFalse().Because("The root-slot middleware must not run on brain endpoints.");

        var api = await client.GetAsync(host.BaseUrl + "/api/probe", cancellationToken);
        await Assert.That(api.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(api.Headers.Contains("X-Root")).IsFalse().Because("The root-slot middleware must not run on the API prefix.");
    }

    /// <summary>
    /// 验证两个插件在相同相对模板下各自归入前缀而不冲突
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TwoPlugins_SameRelativeTemplate_DoNotCollide(CancellationToken cancellationToken)
    {
        await using var host = await StartHostAsync(null, pipeline =>
        {
            pipeline("acme").MapGet("hello", () => "acme");
            pipeline("beta").MapGet("hello", () => "beta");
        });

        using var client = new HttpClient();
        await Assert.That(await client.GetStringAsync(host.BaseUrl + "/furion/acme/hello", cancellationToken)).IsEqualTo("acme");
        await Assert.That(await client.GetStringAsync(host.BaseUrl + "/furion/beta/hello", cancellationToken)).IsEqualTo("beta");
    }

    /// <summary>
    /// 验证默认端点匿名可达，要求授权的端点在插件缺少认证能力时失败关闭
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Authorization_DefaultOpen_RequireAuthorizationProtected(CancellationToken cancellationToken)
    {
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var acme = pipeline("acme");
            acme.MapGet("open", () => "open");
            acme.MapGet("secret", () => "secret").RequireAuthorization();
        });

        using var client = new HttpClient();
        var open = await client.GetAsync(host.BaseUrl + "/furion/acme/open", cancellationToken);
        await Assert.That(open.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var secret = await client.GetAsync(host.BaseUrl + "/furion/acme/secret", cancellationToken);
        await Assert.That(secret.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// 验证未命中终端的前缀请求被挂死中间件阻塞时按时回 504，宿主其他路径继续可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HangingMiddleware_OnPrefixedRequestWithoutEndpoint_Returns504AndHostSurvives(CancellationToken cancellationToken)
    {
        await using var host = await StartHostAsync(options => options.PluginCall.InvocationTimeout = TimeSpan.FromMilliseconds(500), pipeline =>
        {
            var acme = pipeline("acme");
            acme.Use(static async (HttpContext context, RequestDelegate next) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
            });
        });

        using var client = new HttpClient();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        var hung = await client.GetAsync(host.BaseUrl + "/furion/acme/hang", cancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        await Assert.That(DateTimeOffset.UtcNow < deadline).IsTrue().Because("The hung middleware must return 504 within the bounded time and must not hang the request.");
        await Assert.That(hung.StatusCode).IsEqualTo(HttpStatusCode.GatewayTimeout);

        await Assert.That(await client.GetStringAsync(host.BaseUrl + "/host-root", cancellationToken)).IsEqualTo("root");
    }

    /// <summary>
    /// 验证最小 API 的权限声明补 Furion 策略，空 Authorize 保持原样交给宿主默认策略
    /// </summary>
    [Test]
    public async Task MinimalApi_AuthorizationMetadata_IsNormalized()
    {
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var acme = pipeline("acme");
            acme.MapGet("permission", () => "permission").RequireFurionPermission("probe.read");
            acme.MapGet("authorize", () => "authorize").RequireAuthorization();
            acme.MapGet("anonymous", () => "anonymous").AllowAnonymous();
        });

        var endpoints = host.App.Services.GetRequiredService<FurionPluginEndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(static endpoint => endpoint.RoutePattern.RawText?.Contains("/acme/", StringComparison.Ordinal) == true)
            .ToDictionary(static endpoint => endpoint.RoutePattern.RawText!, StringComparer.Ordinal);

        var permission = endpoints["/furion/acme/permission"];
        await Assert.That(permission.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!.Permission).IsEqualTo("acme.probe.read");
        await Assert.That(permission.Metadata.GetOrderedMetadata<IAuthorizeData>()).Contains(static data => data.Policy == FurionDefaults.FurionPolicyName);

        var authorize = endpoints["/furion/acme/authorize"];
        var authorizeData = authorize.Metadata.GetOrderedMetadata<IAuthorizeData>();
        await Assert.That(authorizeData).HasSingleItem();
        await Assert.That(string.IsNullOrEmpty(authorizeData[0].Policy)).IsTrue().Because("An empty Authorize written by a plugin must stay untouched, so the host default policy decides the scheme.");
        await Assert.That(authorizeData).DoesNotContain(static data => data.Policy == FurionDefaults.FurionPolicyName);

        var anonymous = endpoints["/furion/acme/anonymous"];
        await Assert.That(anonymous.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!.Anonymous).IsTrue();
    }

    /// <summary>
    /// 验证根槽与管理槽的插件管理面边界
    /// </summary>
    /// <param name="slot">挂载槽位</param>
    /// <param name="expected">期望的管理面解析结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments(FurionPluginMountSlot.Root, "none")]
    [Arguments(FurionPluginMountSlot.Admin, "admin")]
    public async Task HostPlatformGrant_RootAndAdmin_RespectPluginAdministrationBoundary(FurionPluginMountSlot slot, string expected, CancellationToken cancellationToken)
    {
        var record = new FurionPluginRecord
        {
            PluginId = "privileged",
            Manifest = new FurionPluginManifest
            {
                Id = "privileged",
                Name = "privileged",
                Version = "1.0.0",
                MountAt = slot
            },
            State = FurionPluginState.Enabled,
            InstallPath = Path.GetTempPath(),
            InstalledAt = DateTimeOffset.UtcNow
        };

        await using var host = await StartHostAsync(
            null,
            pipeline => pipeline("privileged").MapGet("admin-probe", static (HttpContext context) =>
                context.RequestServices.GetService(typeof(IFurionPluginAdministration)) is null ? "none" : "admin"),
            slot,
            record);

        using var client = new HttpClient();
        var prefix = slot is FurionPluginMountSlot.Admin ? "/furion/" : "/";
        await Assert.That(await client.GetStringAsync(host.BaseUrl + prefix + "admin-probe", cancellationToken)).IsEqualTo(expected);
    }

    /// <summary>
    /// 插件受控管道工厂
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>绑定插件标识的受控装配管道</returns>
    private delegate IFurionModulePipeline PluginPipelineFactory(string pluginId);

    /// <summary>
    /// 启动真实宿主并在平台装配之后、启动之前装配插件管道
    /// </summary>
    /// <param name="configureOptions">大脑配置调整</param>
    /// <param name="configurePlugins">插件管道装配动作</param>
    /// <param name="slot">插件挂载槽，默认普通插件槽</param>
    /// <param name="record">插件记录，空表示不登记记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动宿主与基地址</returns>
    private static async Task<HostHandle> StartHostAsync(Action<FurionOptions>? configureOptions, Action<PluginPipelineFactory> configurePlugins, FurionPluginMountSlot slot = FurionPluginMountSlot.Plugin, FurionPluginRecord? record = null, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0"]);
        var registry = new TestHelpers.FakeRouteRegistry();
        if (record is not null)
        {
            registry.Records.Add(record);
        }

        builder.Services.AddSingleton<IFurionPluginRegistry>(registry);
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion(options =>
        {
            options.Modules.LogOrderEnabled = false;
            configureOptions?.Invoke(options);
        });
        var app = builder.Build();
        app.UseFurion();
        app.MapGet("/host-root", () => "root");

        var pipelines = new Dictionary<string, FurionPluginActivationPipeline>(StringComparer.Ordinal);
        var endpointSource = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        var table = app.Services.GetRequiredService<FurionPluginPipelineTable>();
        var serverFeatures = new FeatureCollection();
        IFurionModulePipeline Factory(string pluginId)
        {
            if (!pipelines.TryGetValue(pluginId, out var pipeline))
            {
                pipeline = new FurionPluginActivationPipeline(pluginId, slot, app.Services, endpointSource, table, serverFeatures);
                pipelines[pluginId] = pipeline;
            }

            return pipeline;
        }

        configurePlugins(Factory);
        foreach (var pipeline in pipelines.Values)
        {
            pipeline.Attach();
        }

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return new HostHandle(app, app.Urls.First());
    }

    /// <summary>
    /// 验证 UseWhen 的分支中间件只在谓词命中时执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseWhen_BranchMiddleware_RunsOnlyWhenPredicateMatches(CancellationToken cancellationToken)
    {
        var hits = 0;
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var acme = pipeline("acme");
            acme.UseWhen(static context => context.Request.Path.StartsWithSegments("/branch"), branch =>
            {
                branch.Use((HttpContext context, RequestDelegate next) =>
                {
                    Interlocked.Increment(ref hits);
                    return next(context);
                });
            });
            acme.MapGet("/branch/ping", () => "branch");
            acme.MapGet("/plain/ping", () => "plain");
        });

        using var client = new HttpClient();
        await client.GetAsync(host.BaseUrl + "/furion/acme/plain/ping", cancellationToken);
        await Assert.That(Volatile.Read(ref hits)).IsEqualTo(0);

        await client.GetAsync(host.BaseUrl + "/furion/acme/branch/ping", cancellationToken);
        await Assert.That(Volatile.Read(ref hits)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证插件前缀下没有端点的在飞请求在插件停用时被取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PrefixedMiddlewareRequest_IsCancelledOnDisable(CancellationToken cancellationToken)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observedAbort = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = await StartHostAsync(null, pipeline =>
        {
            var acme = pipeline("acme");
            acme.Use(async (HttpContext context, RequestDelegate next) =>
            {
                entered.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
                }
                catch (OperationCanceledException)
                {
                    observedAbort.TrySetResult();
                    throw;
                }

                await next(context);
            });
        });

        using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl) };
        var request = client.GetAsync("furion/acme/hang", cancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        var tracker = host.App.Services.GetRequiredService<FurionPluginRequestTracker>();
        tracker.CancelAll("acme");
        var completed = await Task.WhenAny(request, Task.Delay(TimeSpan.FromSeconds(5), cancellationToken)) == request;
        try
        {
            await request;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
        }

        await Assert.That(completed).IsTrue().Because("Disabling a plugin must cancel its in-flight prefixed middleware request.");
        await observedAbort.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
    }

    /// <summary>
    /// 模块管道集成测试的宿主句柄
    /// </summary>
    /// <remarks>
    /// 包住已启动的 WebApplication 与监听基地址。
    /// Dispose 限时停止宿主，测试结束不留下运行进程。
    /// </remarks>
    /// <param name="App">宿主应用</param>
    /// <param name="BaseUrl">监听基地址</param>
    private sealed record HostHandle(WebApplication App, string BaseUrl) : IAsyncDisposable
    {
        /// <summary>
        /// 限时停止宿主
        /// </summary>
        /// <returns>停止完成的任务</returns>
        public async ValueTask DisposeAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await App.StopBoundedAsync(cancellationToken: timeout.Token);
        }
    }
}
