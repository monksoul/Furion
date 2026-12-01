// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using System.Net;
using System.Net.Sockets;

namespace Furion.Benchmarks.Http;

/// <summary>
/// 插件运行时管道往返基准
/// </summary>
/// <remarks>
/// 宿主指承载请求的 Web 服务，管道指请求从进入到返回经过的一串处理步骤。
/// 客户端复用同一条连接，测到的延迟不含建连接开销。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class FurionPipelineRoundTripBenchmarks
{
    /// <summary>
    /// 被测 Web 宿主
    /// </summary>
    private WebApplication? _app;

    /// <summary>
    /// 复用连接的 HTTP 客户端
    /// </summary>
    private HttpClient? _http;

    /// <summary>
    /// 基准开始前起本地宿主并预热一次请求
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var port = FreePort();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        builder.AddFurion();
        var app = builder.Build();
        app.UseFurion();
        app.MapGet("/bench/hello", static () => Results.Text("hello"));
        app.StartAsync().GetAwaiter().GetResult();

        _app = app;
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

        _http.GetStringAsync("/bench/hello").GetAwaiter().GetResult();
    }

    /// <summary>
    /// 发一次本地请求并读完整响应
    /// </summary>
    /// <returns>响应文本</returns>
    [Benchmark]
    public Task<string> RequestRoundTrip() => _http!.GetStringAsync("/bench/hello");

    /// <summary>
    /// 基准结束后关停宿主并释放客户端
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _http?.Dispose();
        if (_app is not null)
        {
            _app.StopAsync().GetAwaiter().GetResult();
            _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// 取本机一个空闲端口
    /// </summary>
    /// <returns>空闲端口号</returns>
    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
