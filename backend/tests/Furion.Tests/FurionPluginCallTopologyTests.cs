// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting;

namespace Furion.Tests;

/// <summary>
/// 真实多拓扑插件互调的端到端测试集合
/// </summary>
/// <remarks>
/// 真实宿主、真实回环 HTTP、真实签名与深度传播，在 alpha/beta/gamma 三个逻辑插件之间跑嵌套调用。
/// 覆盖链、扇出/扇入、成功直返 T、非 2xx 远端异常、环由深度上限终止、插件卸载后干净失败。
/// 插件是同一测试进程内的逻辑插件标识，端点经真实互调管线往返。
/// 真实独立 ALC 插件的装载与卸载规模见 FurionPluginRuntimeChainTests。
/// </remarks>
public sealed class FurionPluginCallTopologyTests
{
    /// <summary>
    /// 验证链状互调 alpha 调 beta 调 gamma 逐层嵌套并把结果回传
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Chain_AlphaCallsBetaCallsGamma_ResultPropagatesBack(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([
            ("alpha", "/entry", nameof(TopologyFixtures.ChainEntry), false, null),
            ("beta", "/step", nameof(TopologyFixtures.ChainStep), true, null),
            ("gamma", "/leaf", nameof(TopologyFixtures.ChainLeaf), true, null)], cancellationToken: cancellationToken);

        var result = await CallEntryDirectlyAsync(app, "/furion/alpha/entry");

        await Assert.That(result).IsEqualTo("alpha<-beta<-gamma");
    }

    /// <summary>
    /// 验证扇出扇入，alpha 并发调用 beta 与 gamma 并聚合两路结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FanOut_AlphaCallsBetaAndGammaConcurrently_AggregatesBoth(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([
            ("alpha", "/entry", nameof(TopologyFixtures.FanOutEntry), false, null),
            ("beta", "/leaf", nameof(TopologyFixtures.FanOutBeta), true, null),
            ("gamma", "/leaf", nameof(TopologyFixtures.FanOutGamma), true, null)], cancellationToken: cancellationToken);

        var result = await CallEntryDirectlyAsync(app, "/furion/alpha/entry");

        await Assert.That(result).IsEqualTo("B+G");
    }

    /// <summary>
    /// 验证成功响应体直反序列化为强类型 T
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TypedRoundTrip_JsonBody_ReturnsDeserializedT(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/person", nameof(TopologyFixtures.Person), true, null)], cancellationToken: cancellationToken);

        var person = await CreateClient(app, "alpha").GetAsync<TopologyFixtures.PersonDto>("beta", "person", cancellationToken);

        await Assert.That(person).IsNotNull();
        await Assert.That(person.Name).IsEqualTo("furion");
        await Assert.That(person.Age).IsEqualTo(42);
    }

    /// <summary>
    /// 验证二进制响应体经逃生舱 SendAsync 原样取回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BinaryRoundTrip_SendAsync_RawBytesPreserved(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/bytes", nameof(TopologyFixtures.Bytes), true, null)], cancellationToken: cancellationToken);

        using var response = await CreateClient(app, "alpha").SendAsync(
            "beta", new HttpRequestMessage(HttpMethod.Get, "bytes"), HttpCompletionOption.ResponseContentRead, cancellationToken);

        response.EnsureSuccessStatusCode();
        await Assert.That(await response.Content.ReadAsByteArrayAsync(cancellationToken)).IsEquivalentTo(new byte[] { 1, 2, 3, 4 }, CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证目标插件返回非 2xx 时抛出携带目标标识与状态码的远端异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RemoteFailure_BetaReturns500_ThrowsWithTargetAndStatus(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("beta", "/boom", nameof(TopologyFixtures.Boom), true, null)], cancellationToken: cancellationToken);

        var exception = (await Assert.That(async () => await CreateClient(app, "alpha").GetAsync<string>("beta", "boom", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.remote_failed");
        await Assert.That(exception.TargetPluginId).IsEqualTo("beta");
        await Assert.That(exception.HttpStatusCode).IsEqualTo(500);
    }

    /// <summary>
    /// 验证 alpha 调 beta 再调回 alpha 的环由深度上限终止
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Ring_AlphaCallsBetaCallsAlpha_TerminatesByDepthLimit(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([
            ("alpha", "/loop", nameof(TopologyFixtures.LoopFromAlpha), false, null),
            ("beta", "/loop", nameof(TopologyFixtures.LoopFromBeta), true, null)], maxInteropDepth: 2, cancellationToken);

        using var http = new HttpClient { BaseAddress = new(app.Urls.First()) };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var response = await http.GetAsync("/furion/alpha/loop", cts.Token);

        await Assert.That(response.StatusCode).IsNotSuccess().Because($"ring should terminate with a non-success status, got {(int)response.StatusCode}.");
    }

    /// <summary>
    /// 用裸 HttpClient 直接打匿名入口端点并取回反序列化后的字符串
    /// </summary>
    /// <param name="app">已启动的 Web 应用</param>
    /// <param name="path">入口路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>反序列化后的响应文本</returns>
    private static async Task<string> CallEntryDirectlyAsync(WebApplication app, string path, CancellationToken cancellationToken = default)
    {
        using var http = new HttpClient { BaseAddress = new(app.Urls.First()) };
        return await http.GetStringAsync(path, cancellationToken);
    }

    /// <summary>
    /// 验证插件端点移除后互调干净失败、不留陈旧代理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AfterPluginEndpointRemoved_CallFailsCleanlyWithoutStaleProxy(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("delta", "/leaf", nameof(TopologyFixtures.Leaf), true, null)], cancellationToken: cancellationToken);
        var client = CreateClient(app, "alpha");

        await Assert.That(await client.GetAsync<string>("delta", "leaf", cancellationToken)).IsEqualTo("delta");

        app.Services.GetRequiredService<FurionPluginEndpointDataSource>().RemovePlugin("delta");

        var exception = (await Assert.That(async () => await client.GetAsync<string>("delta", "leaf", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.remote_failed");
        await Assert.That(exception.TargetPluginId).IsEqualTo("delta");
        await Assert.That(exception.HttpStatusCode).IsEqualTo(404);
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
    /// 装配并启动多拓扑互调测试宿主
    /// </summary>
    /// <param name="declarations">端点声明组</param>
    /// <param name="maxInteropDepth">互调深度上限，默认 8</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 应用</returns>
    private static async Task<WebApplication> BootAsync((string PluginId, string Path, string Handler, bool InteropOnly, string[]? Callers)[] declarations, int maxInteropDepth = 8, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = TestHelpers.CreateTempDirectory(), EnvironmentName = "Test" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion(options => options.PluginCall.MaxDepth = maxInteropDepth);
        var app = builder.Build();
        app.UseFurion();
        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        foreach (var (pluginId, path, handler, interopOnly, callers) in declarations)
        {
            var declaration = new FurionPluginEndpoint
            {
                Method = "GET",
                Path = path,
                Handler = "Furion.Tests.TopologyFixtures:" + handler,
                Anonymous = !interopOnly,
                InteropOnly = interopOnly,
                InteropCallers = callers ?? []
            };
            source.Add(FurionDeclarativeEndpointFactory.Create(pluginId, declaration, typeof(TopologyFixtures).Assembly, app.Services));
        }

        await app.StartBoundedAsync(cancellationToken: cancellationToken).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        TopologyFixtures.Factory = app.Services.GetRequiredService<FurionPluginEndpointClientFactory>();
        return app;
    }
}

/// <summary>
/// 多拓扑互调端点处理器夹具
/// </summary>
/// <remarks>
/// 链与环的处理器从 DI 取互调客户端工厂，按当前插件标识创建归属自身的客户端再向下一跳发起互调。
/// 扇出处理器并发发起两路互调后聚合，模拟扇入。
/// </remarks>
internal static class TopologyFixtures
{
    /// <summary>
    /// 互调客户端工厂，由宿主启动后从根容器注入
    /// </summary>
    /// <remarks>
    /// 处理器用它按当前插件标识创建归属自身的客户端。
    /// 深度经共享的异步本地深度器跨跳传播。
    /// </remarks>
    public static FurionPluginEndpointClientFactory? Factory;

    /// <summary>
    /// 链末端，固定返回 gamma
    /// </summary>
    /// <returns>固定文本 gamma</returns>
    public static string ChainLeaf() => "gamma";

    /// <summary>
    /// 链中段，调用 gamma 并把结果拼到 beta 前缀后回传
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>拼接后的链结果</returns>
    public static async Task<string> ChainStep(CancellationToken cancellationToken)
    {
        var leaf = await Factory!.Create("beta").GetAsync<string>("gamma", "leaf", cancellationToken);
        return "beta<-" + leaf;
    }

    /// <summary>
    /// 链入口，调用 beta 并把结果拼到 alpha 前缀后回传
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>拼接后的链结果</returns>
    public static async Task<string> ChainEntry(CancellationToken cancellationToken)
    {
        var step = await Factory!.Create("alpha").GetAsync<string>("beta", "step", cancellationToken);
        return "alpha<-" + step;
    }

    /// <summary>
    /// 扇出 beta 叶子，固定返回 B
    /// </summary>
    /// <returns>固定文本 B</returns>
    public static string FanOutBeta() => "B";

    /// <summary>
    /// 扇出 gamma 叶子，固定返回 G
    /// </summary>
    /// <returns>固定文本 G</returns>
    public static string FanOutGamma() => "G";

    /// <summary>
    /// 扇出入口，并发调用 beta 与 gamma 后聚合
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>两路结果以加号聚合</returns>
    public static async Task<string> FanOutEntry(CancellationToken cancellationToken)
    {
        var client = Factory!.Create("alpha");
        var beta = client.GetAsync<string>("beta", "leaf", cancellationToken);
        var gamma = client.GetAsync<string>("gamma", "leaf", cancellationToken);
        var results = await Task.WhenAll(beta, gamma);
        return results[0] + "+" + results[1];
    }

    /// <summary>
    /// 强类型往返用的人员数据
    /// </summary>
    /// <param name="Name">姓名</param>
    /// <param name="Age">年龄</param>
    public sealed record PersonDto(string Name, int Age);

    /// <summary>
    /// 返回人员对象，验证响应体直反序列化为强类型 T
    /// </summary>
    /// <returns>固定人员对象</returns>
    public static PersonDto Person() => new("furion", 42);

    /// <summary>
    /// 返回固定字节数组，验证逃生舱原样取回二进制
    /// </summary>
    /// <returns>固定字节数组</returns>
    public static byte[] Bytes() => [1, 2, 3, 4];

    /// <summary>
    /// 返回 500 状态，验证远端异常映射
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    public static void Boom(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    }

    /// <summary>
    /// 环用叶子，固定返回 delta
    /// </summary>
    /// <returns>固定文本 delta</returns>
    public static string Leaf() => "delta";

    /// <summary>
    /// 环在 alpha 侧的一跳，以 alpha 身份调 beta
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不会正常返回，环在深度上限处被远端拒绝</returns>
    public static Task<string> LoopFromAlpha(CancellationToken cancellationToken) =>
        Factory!.Create("alpha").GetAsync<string>("beta", "loop", cancellationToken);

    /// <summary>
    /// 环在 beta 侧的一跳，以 beta 身份调 alpha
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不会正常返回，环在深度上限处被远端拒绝</returns>
    public static Task<string> LoopFromBeta(CancellationToken cancellationToken) =>
        Factory!.Create("beta").GetAsync<string>("alpha", "loop", cancellationToken);
}
