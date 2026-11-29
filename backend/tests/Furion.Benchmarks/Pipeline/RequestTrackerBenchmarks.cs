// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Http;

namespace Furion.Benchmarks.Pipeline;

/// <summary>
/// 插件请求跟踪器基准，测登记与注销在途请求要多久、分配多少内存
/// </summary>
/// <remarks>
/// 在途请求指已经进来、还没处理完的请求。
/// 跟踪器记下每个请求，插件卸载时可以一次取消它的全部请求。
/// 请求数由基准参数 RequestCount 决定，取值 1、64 或 256。
/// 每次调用新建跟踪器，登记量不跨调用累积，各次测量互不影响。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class RequestTrackerBenchmarks
{
    /// <summary>
    /// 请求数，取值 1、64 或 256
    /// </summary>
    [Params(1, 64, 256)]
    public int RequestCount { get; set; }

    /// <summary>
    /// 登记全部请求
    /// </summary>
    [Benchmark(Baseline = true)]
    public void RegisterAll()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = new DefaultHttpContext();
        for (var index = 0; index < RequestCount; index++)
        {
            tracker.Register("acme-bench-plugin", context);
        }
    }

    /// <summary>
    /// 登记后全部注销
    /// </summary>
    [Benchmark]
    public void RegisterAndReleaseAll()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = new DefaultHttpContext();
        var handles = new FurionPluginRequestIdentity[RequestCount];
        for (var index = 0; index < RequestCount; index++)
        {
            handles[index] = tracker.Register("acme-bench-plugin", context);
        }

        foreach (var handle in handles)
        {
            tracker.Release("acme-bench-plugin", handle);
        }
    }

    /// <summary>
    /// 登记后一次取消插件全部请求
    /// </summary>
    /// <returns>取消的请求数</returns>
    [Benchmark]
    public int RegisterAndCancelAll()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = new DefaultHttpContext();
        for (var index = 0; index < RequestCount; index++)
        {
            tracker.Register("acme-bench-plugin", context);
        }

        return tracker.CancelAll("acme-bench-plugin");
    }
}
