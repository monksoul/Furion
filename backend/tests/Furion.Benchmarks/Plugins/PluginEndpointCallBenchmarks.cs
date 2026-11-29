// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Web.PluginCall;
using System.Net;
using System.Text;

namespace Furion.Benchmarks.Plugins;

/// <summary>
/// 插件出站端点互调基准
/// </summary>
/// <remarks>
/// 互调指一个插件按路由调用另一个插件对外提供的端点。
/// 基准用假消息处理器代替真实网络，只测拼路由、加签名与解析响应。
/// 签名指给请求加上调用方标识与校验信息，供接收方验证来源。
/// 测量结果不含网络往返，网络真实耗时不能看这个数。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginEndpointCallBenchmarks
{
    /// <summary>
    /// 被测出站客户端
    /// </summary>
    private FurionPluginEndpointClient _client = default!;

    /// <summary>
    /// 基准开始前建立指向假处理器的客户端
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var http = new HttpClient(new StubHandler()) { BaseAddress = new Uri("http://127.0.0.1:9/furion/") };
        _client = new FurionPluginEndpointClient(
            static target => target,
            "acme-bench-caller",
            "http://127.0.0.1:9",
            http,
            new FurionPluginCallKey(),
            new FurionPluginCallDepth(),
            tenant: null,
            timeProvider: TimeProvider.System);
    }

    /// <summary>
    /// 发一次 GET 互调并读尽响应
    /// </summary>
    /// <returns>响应消息</returns>
    [Benchmark(Baseline = true)]
    public async Task<HttpResponseMessage> SendGetAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "acme-bench-plugin/demo/hello");
        var response = await _client.SendAsync("acme-bench-plugin", request, HttpCompletionOption.ResponseContentRead, CancellationToken.None);
        await response.Content.ReadAsStringAsync(CancellationToken.None);
        return response;
    }

    /// <summary>
    /// 发一次带 JSON 体的 POST 互调并读尽响应
    /// </summary>
    /// <returns>响应消息</returns>
    [Benchmark]
    public async Task<HttpResponseMessage> SendPostAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "acme-bench-plugin/demo/ping")
        {
            Content = new StringContent("""{"value":1}""", Encoding.UTF8, "application/json")
        };
        var response = await _client.SendAsync("acme-bench-plugin", request, HttpCompletionOption.ResponseContentRead, CancellationToken.None);
        await response.Content.ReadAsStringAsync(CancellationToken.None);
        return response;
    }

    /// <summary>
    /// 用命名客户端发一次 GET 互调，并由原生 JSON 扩展反序列化为 T
    /// </summary>
    /// <returns>反序列化得到的样例对象</returns>
    [Benchmark]
    public async Task<Pong?> GetTypedAsync()
    {
        using var named = _client.GetClient("acme-bench-plugin");
        return await named.GetFromJsonAsync<Pong>("acme-bench-plugin/demo/ping", CancellationToken.None);
    }

    /// <summary>
    /// 强类型响应样例
    /// </summary>
    /// <param name="Ok">是否成功</param>
    /// <param name="Value">数值</param>
    public sealed record Pong(bool Ok, int Value);

    /// <summary>
    /// 不联网的假 HTTP 消息处理器，代替真实网络
    /// </summary>
    /// <remarks>
    /// 不联网，收到请求就回一段固定 JSON。
    /// 只覆盖客户端拼路由、加签名、读响应，不包含网络往返。
    /// </remarks>
    private sealed class StubHandler : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ok":true,"value":1}""", Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
