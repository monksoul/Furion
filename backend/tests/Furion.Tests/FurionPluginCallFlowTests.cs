// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件互调的端到端测试集合
/// </summary>
/// <remarks>
/// 真实宿主与真实传输，覆盖调用方身份、租户传播与调用方清单。
/// 还覆盖强制拒绝、深度上限、外部请求放行与自调禁止。
/// </remarks>
public sealed class FurionPluginCallFlowTests
{
    /// <summary>
    /// 验证万次真实 HTTP 互调无一丢失且在 60 秒内跑完
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Scale_TenThousandPluginHttpCalls_AllSucceedWithoutLoss(CancellationToken cancellationToken)
        => await FurionScaleCoreRunner.RunOnceAsync("plugin-calls", Core_Scale_TenThousandPluginHttpCalls_AllSucceedWithoutLoss, cancellationToken);

    /// <summary>
    /// 万级插件 HTTP 调用规模用例的共享执行主体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    internal async Task Core_Scale_TenThousandPluginHttpCalls_AllSucceedWithoutLoss(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/whoami", "PluginCallRouteFixtures:WhoAmI", true, null)]);
        var client = CreateClient(app, "alpha");
        var stopwatch = Stopwatch.StartNew();

        for (var index = 0; index < 10_000; index++)
        {
            var result = await client.GetAsync<string>("beta", "whoami", cancellationToken);
            await Assert.That(result).IsEqualTo("alpha|-");
        }

        stopwatch.Stop();
        await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(60)).IsTrue().Because($"ten thousand plugin calls took {stopwatch.Elapsed.TotalSeconds:F1}s.");
    }

    /// <summary>
    /// 验证插件到插件的互调端到端成功且目标端点读到已验证调用方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_PluginToPlugin_VerifiedCallerRead(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/whoami", "PluginCallRouteFixtures:WhoAmI", true, null)]);

        var result = await CreateClient(app, "alpha").GetAsync<string>("beta", "whoami", cancellationToken);

        await Assert.That(result).IsEqualTo("alpha|-");
    }

    /// <summary>
    /// 验证调用方声明租户时目标端点读到同一租户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_TenantPropagatedToVerifiedCaller(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/whoami", "PluginCallRouteFixtures:WhoAmI", true, null)]);
        var tenant = (FurionTenant)app.Services.GetRequiredService<IFurionTenant>();
        using var scope = tenant.Change(new FurionTenantIdentity("acme"));

        var result = await CreateClient(app, "alpha").GetAsync<string>("beta", "whoami", cancellationToken);

        await Assert.That(result).IsEqualTo("alpha|acme");
    }

    /// <summary>
    /// 验证命名客户端调用时查询串随路径一起转发
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_QueryString_PreservedOnNamedClientCall(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/query", "PluginCallRouteFixtures:Query", true, null)]);
        using var named = CreateClient(app, "alpha").GetClient("beta");

        using var response = await named.GetAsync("query?x=1&y=two", cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(body).IsEqualTo("?x=1&y=two");
    }

    /// <summary>
    /// 验证调用方清单外的互调被拒并抛远端失败错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_CallerOutsideDeclaredList_Rejected(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/whoami", "PluginCallRouteFixtures:WhoAmI", false, ["gamma"])]);

        using var named = CreateClient(app, "alpha").GetClient("beta");
        using var request = new HttpRequestMessage(HttpMethod.Get, "whoami");
        var exception = (await Assert.That(async () => await named.SendAsync(request, cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.remote_failed");
        await Assert.That(exception.Message).Contains("401");
    }

    /// <summary>
    /// 验证调用方清单内的互调照常放行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_CallerInsideDeclaredList_Passes(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/whoami", "PluginCallRouteFixtures:WhoAmI", false, ["alpha"])]);

        var result = await CreateClient(app, "alpha").GetAsync<string>("beta", "whoami", cancellationToken);

        await Assert.That(result).IsEqualTo("alpha|-");
    }

    /// <summary>
    /// 验证强制插件调用端点拒绝未携带互调头的外部请求
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_ForcedEndpoint_UnsignedRequestRejected(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/whoami", "PluginCallRouteFixtures:WhoAmI", true, null)]);
        using var client = new HttpClient();

        using var response = await client.GetAsync(app.Urls.First() + "/furion/beta/whoami", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(response)).IsEqualTo("request.plugin_call_missing");
    }

    /// <summary>
    /// 验证未开互调强制与调用方清单的端点照常接受外部请求
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_UnforcedEndpoint_ExternalRequestPasses(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("gamma", "/open", "PluginCallRouteFixtures:WhoAmI", false, null)]);
        using var client = new HttpClient();

        using var response = await client.GetAsync(app.Urls.First() + "/furion/gamma/open", cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(body).IsEqualTo("none");
    }

    /// <summary>
    /// 验证运行期映射端点同样能读到已验证调用方且免用户令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_RuntimeMappedEndpoint_VerifiedCallerRead(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([]);
        AddEcho(app);

        var result = await CreateClient(app, "alpha").GetAsync<string>("beta", "echo", cancellationToken);

        await Assert.That(result).IsEqualTo("alpha|-");
    }

    /// <summary>
    /// 验证运行期映射端点未携带互调头时返回未授权
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_RuntimeMappedEndpoint_UnsignedRequestRejected(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([]);
        AddEcho(app);
        using var client = new HttpClient();

        using var response = await client.GetAsync(app.Urls.First() + "/furion/beta/echo", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// 验证自调在请求离开进程之前被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_SelfCall_Rejected(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("alpha", "/whoami", "PluginCallRouteFixtures:WhoAmI", true, null)]);

        var exception = (await Assert.That(async () => await CreateClient(app, "alpha").GetAsync<string>("alpha", "whoami", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.self_call");
    }

    /// <summary>
    /// 验证调用链深度超限的互调抛远端失败错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EndToEnd_DepthLimit_RejectsChainedCall(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/whoami", "PluginCallRouteFixtures:WhoAmI", true, null)], maxInteropDepth: 1);
        using var depthScope = app.Services.GetRequiredService<FurionPluginCallDepth>().Enter(1);

        using var named = CreateClient(app, "alpha").GetClient("beta");
        using var request = new HttpRequestMessage(HttpMethod.Get, "whoami");
        var exception = (await Assert.That(async () => await named.SendAsync(request, cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.remote_failed");
        await Assert.That(exception.Message).Contains("401");
    }

    /// <summary>
    /// 创建指定调用方的端点调用客户端
    /// </summary>
    /// <param name="app">已启动的 Web 应用</param>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <returns>端点调用客户端</returns>
    private static IFurionPluginEndpointClient CreateClient(WebApplication app, string callerPluginId)
    {
        var registry = app.Services.GetRequiredService<FurionDynamicServiceRegistry>();
        return (IFurionPluginEndpointClient)registry.ResolveForConsumer(
            typeof(IFurionPluginEndpointClient), callerPluginId)!;
    }

    /// <summary>
    /// 给 beta 加一个回写调用方的 <c>/echo</c> 端点
    /// </summary>
    /// <param name="app">已启动的 Web 应用</param>
    private static void AddEcho(WebApplication app)
    {
        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        var endpoint = new FurionPluginEndpoint
        {
            Method = "GET",
            Path = "/echo",
            Handler = "PluginCallRouteFixtures:WhoAmI",
            Anonymous = false,
            InteropCallers = ["alpha"]
        };
        source.Add(FurionDeclarativeEndpointFactory.Create(
            "beta", endpoint, typeof(PluginCallRouteFixtures).Assembly, app.Services));
    }

    /// <summary>
    /// 读取响应稳定错误码
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>稳定错误码</returns>
    private static async Task<string> ReadErrorCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return document.RootElement.GetProperty("code").GetString()!;
    }

    /// <summary>
    /// 装配并启动互调测试宿主
    /// </summary>
    /// <param name="declarations">端点声明组</param>
    /// <param name="maxInteropDepth">互调深度上限，默认空表示取平台默认值</param>
    /// <param name="configure">宿主配置回调，默认空表示不附加</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 应用</returns>
    private static async Task<WebApplication> BootAsync((string PluginId, string Path, string Handler, bool InteropOnly, string[]? Callers)[] declarations, int? maxInteropDepth = null, Action<FurionOptions>? configure = null, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = TestHelpers.CreateTempDirectory(), EnvironmentName = "Test" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion(options =>
        {
            options.PluginCall.MaxDepth = maxInteropDepth ?? FurionDefaults.MaxPluginCallDepth;
            configure?.Invoke(options);
        });
        var app = builder.Build();
        app.UseFurion();
        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        foreach (var (pluginId, path, handler, interopOnly, callers) in declarations)
        {
            var scoped = interopOnly || callers is { Length: > 0 };
            var declaration = new FurionPluginEndpoint { Method = "GET", Path = path, Handler = handler, Anonymous = !scoped, InteropOnly = interopOnly, InteropCallers = callers ?? [] };
            source.Add(FurionDeclarativeEndpointFactory.Create(pluginId, declaration, typeof(PluginCallRouteFixtures).Assembly, app.Services));
        }

        await app.StartBoundedAsync(cancellationToken: cancellationToken).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        return app;
    }
}

/// <summary>
/// 互调端点处理器夹具
/// </summary>
/// <remarks>
/// 处理器返回调用方插件标识与租户标识，没有调用方时返回 <c>none</c>。
/// 测试用它断言目标端点读到了已验证调用方，并确认租户标识随请求传到目标端点。
/// </remarks>
public static class PluginCallRouteFixtures
{
    /// <summary>
    /// 回写已验证调用方与租户
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>调用方标识与租户标识</returns>
    public static string WhoAmI(HttpContext context)
    {
        var caller = context.Features.Get<IFurionPluginCallerFeature>();
        return caller is null ? "none" : caller.CallerPluginId + "|" + (caller.TenantId ?? "-");
    }

    /// <summary>
    /// 读取请求查询串
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>请求查询串</returns>
    public static string Query(HttpContext context) => context.Request.QueryString.Value ?? string.Empty;
}
