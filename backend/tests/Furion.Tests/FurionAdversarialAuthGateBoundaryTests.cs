// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 插件在飞请求登记边界对抗测试
/// </summary>
/// <remarks>
/// 覆盖跟踪器缺失直通、跨域预检不登记、普通请求登记后释放，以及下游抛错也释放。
/// </remarks>
public sealed class FurionAdversarialAuthGateBoundaryTests
{
    /// <summary>
    /// 验证缺少请求跟踪器时插件端点仍可直通
    /// </summary>
    [Test]
    public async Task InvokeAsync_TrackerAbsent_PassesThrough()
    {
        var context = CreateContext();
        var nextCalled = false;

        await new FurionPluginRequestTrackingMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }).InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
    }

    /// <summary>
    /// 验证 OPTIONS 预检无论是否带跨域头都直通且不登记
    /// </summary>
    /// <param name="requestedMethod">请求方法</param>
    [Test]
    [Arguments("GET")]
    [Arguments("POST")]
    public async Task InvokeAsync_OptionsPreflight_PassesThrough(string requestedMethod)
    {
        var tracker = new FurionPluginRequestTracker();
        var context = CreateContext();
        context.Request.Method = HttpMethods.Options;
        context.Request.Headers["Access-Control-Request-Method"] = requestedMethod;

        await new FurionPluginRequestTrackingMiddleware(_ => Task.CompletedTask).InvokeAsync(context, tracker);

        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证非 OPTIONS 带跨域头的普通请求仍登记在飞，结束后释放
    /// </summary>
    [Test]
    public async Task InvokeAsync_OrdinaryRequestWithCorsHeaders_RegistersThenReleases()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = CreateContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Headers["Origin"] = "https://studio.example";
        var during = -1;

        await new FurionPluginRequestTrackingMiddleware(_ =>
        {
            during = tracker.Count("demo");
            return Task.CompletedTask;
        }).InvokeAsync(context, tracker);

        await Assert.That(during).IsEqualTo(1);
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证抛错路径也释放登记
    /// </summary>
    [Test]
    public async Task InvokeAsync_NextThrows_ReleasesRegistration()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = CreateContext();

        await Assert.That(async () =>
            await new FurionPluginRequestTrackingMiddleware(_ => throw new InvalidOperationException("boom")).InvokeAsync(context, tracker)).ThrowsExactly<InvalidOperationException>();

        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 创建插件端点上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        context.SetEndpoint(new Endpoint(static _ => Task.CompletedTask, new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo")), "test"));
        return context;
    }
}
