// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Http.Features;

namespace Furion.Tests;

/// <summary>
/// 插件端点在飞请求登记中间件测试
/// </summary>
/// <remarks>
/// 覆盖非插件端点直通、跨域预检不登记、插件取消在飞请求时断连与正常结束释放登记。
/// </remarks>
public sealed class FurionPluginRequestTrackingMiddlewareTests
{
    /// <summary>
    /// 验证非插件端点直接放行且不登记在飞请求
    /// </summary>
    [Test]
    public async Task InvokeAsync_NonPluginEndpoint_PassesThrough()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(tracker).BuildServiceProvider(), Response = { Body = new MemoryStream() } };
        var nextCalled = false;

        await new FurionPluginRequestTrackingMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }).InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证跨域预检直通且不登记在飞请求
    /// </summary>
    [Test]
    public async Task InvokeAsync_CorsPreflight_PassesThroughWithoutRegistration()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = CreateContext(services: new ServiceCollection().AddSingleton(tracker).BuildServiceProvider());
        context.Request.Method = HttpMethods.Options;
        context.Request.Headers["Access-Control-Request-Method"] = "GET";
        var nextCalled = false;

        await new FurionPluginRequestTrackingMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }).InvokeAsync(context, tracker);

        await Assert.That(nextCalled).IsTrue();
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证插件取消执行中请求时断开连接并注销登记
    /// </summary>
    [Test]
    public async Task InvokeAsync_PluginCancelsInFlightRequest_AbortsConnection()
    {
        var tracker = new FurionPluginRequestTracker();
        var lifetime = new ProbeLifetimeFeature();
        var context = CreateContext(services: new ServiceCollection().AddSingleton(tracker).BuildServiceProvider());
        context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
        var nextCalled = 0;

        await new FurionPluginRequestTrackingMiddleware(_ => { nextCalled++; tracker.CancelAll("demo"); return Task.CompletedTask; }).InvokeAsync(context, tracker);

        await Assert.That(nextCalled).IsEqualTo(1);
        await Assert.That(lifetime.Aborts).IsEqualTo(1);
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证正常路径登记与释放严格对称
    /// </summary>
    [Test]
    public async Task InvokeAsync_RequestCompletes_ReleasesRegistration()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = CreateContext(services: new ServiceCollection().AddSingleton(tracker).BuildServiceProvider());
        var counts = new List<int>();

        await new FurionPluginRequestTrackingMiddleware(_ => { counts.Add(tracker.Count("demo")); return Task.CompletedTask; }).InvokeAsync(context, tracker);

        await Assert.That(counts).IsEquivalentTo([1], CollectionOrdering.Matching);
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 创建插件端点上下文
    /// </summary>
    /// <param name="services">请求服务提供器，默认空时新建空容器</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateContext(IServiceProvider? services = null)
    {
        var context = new DefaultHttpContext { RequestServices = services ?? new ServiceCollection().BuildServiceProvider(), Response = { Body = new MemoryStream() } };
        context.SetEndpoint(new Endpoint(static _ => Task.CompletedTask, new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo")), "test"));
        return context;
    }

    /// <summary>
    /// 统计断连次数的请求生命周期特性替身
    /// </summary>
    /// <remarks>
    /// 实现请求生命周期特性，<see cref="IHttpRequestLifetimeFeature.Abort" /> 每次调用把计数器加一。
    /// 供测试断言中间件在插件取消在途请求时是否主动断连。
    /// </remarks>
    private sealed class ProbeLifetimeFeature : IHttpRequestLifetimeFeature
    {
        /// <summary>
        /// 断开连接次数
        /// </summary>
        public int Aborts { get; private set; }

        /// <inheritdoc />
        public CancellationToken RequestAborted { get; set; }

        /// <inheritdoc />
        public void Abort() => Aborts++;
    }
}
