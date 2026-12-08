// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Time.Testing;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 插件端点限时的端到端测试
/// </summary>
/// <remarks>
/// 插件端点只由看门狗限时，原生请求总时限只管宿主端点。
/// 宿主端点不受插件调用限时约束。
/// </remarks>
public sealed class FurionPluginEndpointTimeoutTests
{
    /// <summary>
    /// 验证超时交接后 <c>RequestAborted</c> 仍可用，不会被已释放的超时取消源污染
    /// </summary>
    /// <remarks>
    /// 超时后 <c>RequestAborted</c> 必须指回原令牌。
    /// 否则迟到的读取会撞上 <see cref="ObjectDisposedException" />。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RequestAborted_RemainsUsableAfterTimeout(CancellationToken cancellationToken)
    {
        var timeProvider = new FakeTimeProvider();
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        using var originalAborted = new CancellationTokenSource();
        context.RequestAborted = originalAborted.Token;
        var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var guard = FurionPluginWatchdog.GuardHttpRequestAsync(context, () => hang.Task, TimeSpan.FromMilliseconds(80), "endpoint-aborted", NullLogger.Instance, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        await Assert.That(await guard.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken)).IsFalse();

        await Assert.That(context.RequestAborted).IsEqualTo(originalAborted.Token)
            .Because("The timeout token source is released by the abandonment flow; keeping its token in HttpContext makes late readers throw ObjectDisposedException.");

        timeProvider.Advance(TimeSpan.FromSeconds(31));
        using var registration = context.RequestAborted.Register(static () => { });
        await Assert.That(registration.Token.CanBeCanceled).IsTrue();
    }

    /// <summary>
    /// 验证处理器同步阻塞时仍按限时回写 504
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SynchronouslyBlockedHandler_IsBoundedAndReturnsGatewayTimeout(CancellationToken cancellationToken)
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var originalAborted = context.RequestAborted;
        using var release = new ManualResetEventSlim(false);
        var guardTask = Task.Run(() => FurionPluginWatchdog.GuardHttpRequestAsync(
            context,
            () =>
            {
                release.Wait(TimeSpan.FromSeconds(10));
                return Task.CompletedTask;
            },
            TimeSpan.FromMilliseconds(100),
            "sync-blocked-plugin",
            NullLogger.Instance,
            TimeProvider.System), cancellationToken);

        var completed = await guardTask.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(completed).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
        await Assert.That(context.RequestAborted).IsEqualTo(originalAborted);
        release.Set();
    }

    /// <summary>
    /// 验证插件流式最小 API 端点不被宿主原生总时限截断
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StreamingMinimalApiEndpoint_OutlivesTotalTimeoutWhileWriting(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginCall.InvocationTimeout = TimeSpan.FromMilliseconds(100));
        builder.Services.AddRequestTimeouts(options => options.DefaultPolicy = new RequestTimeoutPolicy
        {
            Timeout = TimeSpan.FromMilliseconds(200)
        });
        await using var app = builder.Build();
        app.UseFurion();
        var pattern = RoutePatternFactory.Parse("/furion/stream-demo/stream");
        var endpoint = new RouteEndpoint(
            async context =>
            {
                context.Response.ContentType = "text/plain";
                for (var index = 0; index < 16; index++)
                {
                    await context.Response.WriteAsync("chunk-" + index, context.RequestAborted);
                    await context.Response.Body.FlushAsync(context.RequestAborted);
                    await Task.Delay(50, context.RequestAborted);
                }
            },
            pattern,
            order: 0,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("stream-demo", Anonymous: true)),
            "stream-demo");
        app.Services.GetRequiredService<FurionPluginEndpointDataSource>().Add(endpoint);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(cancellationToken);

        try
        {
            var address = app.Urls.First(static url => url.StartsWith("http://", StringComparison.Ordinal));
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var response = await client.GetAsync(address + "/furion/stream-demo/stream", cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK)
                .Because("the plugin endpoint timeout is owned by the watchdog, not by the host request total timeout.");
            await Assert.That(body).Contains("chunk-15");
        }
        finally
        {
            await app.StopAsync(cancellationToken);
        }
    }

    /// <summary>
    /// 验证宿主端点不受插件调用限时约束
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostEndpoint_IsNotGovernedByPluginInvocationTimeout(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginCall.InvocationTimeout = TimeSpan.FromMilliseconds(100));
        await using var app = builder.Build();
        app.UseFurion();
        app.MapGet("/slow-native-timeout", async context =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2), context.RequestAborted);
            await context.Response.WriteAsync("late", cancellationToken);
        });
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(cancellationToken);

        try
        {
            var address = app.Urls.First(static url => url.StartsWith("http://", StringComparison.Ordinal));
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var response = await client.GetAsync(address + "/slow-native-timeout", cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(body).EqualTo("late");
        }
        finally
        {
            await app.StopAsync(cancellationToken);
        }
    }
}
