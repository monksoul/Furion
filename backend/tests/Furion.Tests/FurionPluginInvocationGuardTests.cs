// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Http.Features;

namespace Furion.Tests;

/// <summary>
/// 插件终端调用守卫测试
/// </summary>
/// <remarks>
/// 端点元数据可以禁用统一调用限时或覆盖单次请求限时。
/// 流式响应不按普通终端限时。
/// </remarks>
public sealed class FurionPluginInvocationGuardTests
{
    /// <summary>
    /// 验证限时元数据可标注方法与类型
    /// </summary>
    [Test]
    public async Task InvocationMetadata_IsAttributeForMethodsAndTypes()
    {
        var usage = typeof(FurionPluginInvocationMetadataAttribute).GetCustomAttribute<AttributeUsageAttribute>();

        await Assert.That(usage).IsNotNull();
        await Assert.That(usage.ValidOn).IsEqualTo(AttributeTargets.Class | AttributeTargets.Method);
        await Assert.That(usage.AllowMultiple).IsFalse();
    }

    /// <summary>
    /// 验证连续超时达阈值后请求失败且不再执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InvokeAsync_RepeatedTimeouts_QuarantinesAndStopsSpawning(CancellationToken cancellationToken)
    {
        const string pluginId = "spinning-plugin";
        var options = new FurionOptions { PluginCall = new FurionPluginCallOptions { InvocationTimeout = TimeSpan.FromMilliseconds(50) } };
        var invocations = 0;
        var middleware = new FurionPluginInvocationGuardMiddleware(
            async _ =>
            {
                Interlocked.Increment(ref invocations);
                await Task.Delay(TimeSpan.FromMilliseconds(60), CancellationToken.None);
            },
            options,
            NullLoggerFactory.Instance);
        using var services = new ServiceCollection().AddSingleton(TimeProvider.System).BuildServiceProvider();
        FurionInvocationTimeoutQuarantine.Remove(pluginId);
        try
        {
            for (var index = 0; index < FurionInvocationTimeoutQuarantine.Threshold; index++)
            {
                var context = CreateGuardContext(services, pluginId);
                await middleware.InvokeAsync(context);
                await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
                await TestWait.WaitUntilAsync(
                    () => FurionAbandonedInvocationCensus.Count(pluginId) == 0,
                    TimeSpan.FromSeconds(5),
                    cancellationToken);
            }

            var quarantined = CreateGuardContext(services, pluginId);
            await middleware.InvokeAsync(quarantined);

            await Assert.That(quarantined.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
            var deadline = Stopwatch.StartNew();
            while (Volatile.Read(ref invocations) < FurionInvocationTimeoutQuarantine.Threshold && deadline.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(20, cancellationToken);
            }

            await Assert.That(invocations).IsEqualTo(FurionInvocationTimeoutQuarantine.Threshold);
        }
        finally
        {
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
        }
    }

    /// <summary>
    /// 创建带短限时插件端点的守卫上下文
    /// </summary>
    /// <param name="services">请求服务</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateGuardContext(IServiceProvider services, string pluginId)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.SetEndpoint(CreateEndpoint(new FurionPluginInvocationMetadataAttribute { Timeout = TimeSpan.FromMilliseconds(5) }, pluginId));
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>
    /// 验证响应已开始后继续写出不受限时终止
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InvokeAsync_ResponseKeepsWriting_SurvivesInvocationTimeout(CancellationToken cancellationToken)
    {
        var options = new FurionOptions { PluginCall = new FurionPluginCallOptions { InvocationTimeout = TimeSpan.FromSeconds(30) } };
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var middleware = new FurionPluginInvocationGuardMiddleware(
            async context =>
            {
                for (var index = 0; index < 6; index++)
                {
                    await context.Response.Body.WriteAsync("x"u8.ToArray(), cancellationToken);
                    await Task.Delay(15, cancellationToken);
                }

                completion.TrySetResult();
            },
            options,
            NullLoggerFactory.Instance);
        using var services = new ServiceCollection().AddSingleton(TimeProvider.System).BuildServiceProvider();
        var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        context.Response.Body = body;
        context.SetEndpoint(CreateEndpoint(new FurionPluginInvocationMetadataAttribute { Timeout = TimeSpan.FromMilliseconds(30) }));

        await middleware.InvokeAsync(context);
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(body.Length).IsEqualTo(6);
    }

    /// <summary>
    /// 已开始响应的测试用响应特性
    /// </summary>
    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        /// <inheritdoc />
        public int StatusCode { get; set; } = StatusCodes.Status200OK;

        /// <inheritdoc />
        public string? ReasonPhrase { get; set; }

        /// <inheritdoc />
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        /// <inheritdoc />
        public Stream Body { get; set; } = Stream.Null;

        /// <inheritdoc />
        public bool HasStarted => true;

        /// <inheritdoc />
        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        /// <inheritdoc />
        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }

    /// <summary>
    /// 验证禁用限时的端点直接放行
    /// </summary>
    [Test]
    public async Task InvokeAsync_DisableTimeout_RunsWithoutWatchdog()
    {
        var nextCalled = false;
        var options = new FurionOptions { PluginCall = new FurionPluginCallOptions { InvocationTimeout = TimeSpan.FromMilliseconds(1) } };
        var middleware = new FurionPluginInvocationGuardMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            options,
            NullLoggerFactory.Instance);
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        context.SetEndpoint(CreateEndpoint(new FurionPluginInvocationMetadataAttribute { DisableTimeout = true }));

        await middleware.InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
    }

    /// <summary>
    /// 验证端点覆盖的短限时生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InvokeAsync_TimeoutOverride_AppliesEndpointTimeout(CancellationToken cancellationToken)
    {
        var options = new FurionOptions { PluginCall = new FurionPluginCallOptions { InvocationTimeout = TimeSpan.FromSeconds(30) } };
        var middleware = new FurionPluginInvocationGuardMiddleware(
            _ => Task.Delay(TimeSpan.FromSeconds(5), cancellationToken),
            options,
            NullLoggerFactory.Instance);
        using var services = new ServiceCollection().AddSingleton(TimeProvider.System).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.SetEndpoint(CreateEndpoint(new FurionPluginInvocationMetadataAttribute { Timeout = TimeSpan.FromMilliseconds(30) }));

        await middleware.InvokeAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
    }

    /// <summary>
    /// 验证伪造 <c>Accept</c> 事件流不能绕过限时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InvokeAsync_ClientAcceptsEventStreamWithoutEndpointMetadata_StillTimesOut(CancellationToken cancellationToken)
    {
        var options = new FurionOptions { PluginCall = new FurionPluginCallOptions { InvocationTimeout = TimeSpan.FromSeconds(30) } };
        var middleware = new FurionPluginInvocationGuardMiddleware(
            _ => Task.Delay(TimeSpan.FromSeconds(5), cancellationToken),
            options,
            NullLoggerFactory.Instance);
        using var services = new ServiceCollection().AddSingleton(TimeProvider.System).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Headers.Accept = "text/event-stream";
        context.SetEndpoint(CreateEndpoint(new FurionPluginInvocationMetadataAttribute { Timeout = TimeSpan.FromMilliseconds(30) }));

        await middleware.InvokeAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
    }

    /// <summary>
    /// 验证端点声明事件流时跳过终端限时
    /// </summary>
    [Test]
    public async Task InvokeAsync_EndpointProducesEventStream_SkipsWatchdog()
    {
        var nextCalled = false;
        var options = new FurionOptions { PluginCall = new FurionPluginCallOptions { InvocationTimeout = TimeSpan.FromMilliseconds(1) } };
        var middleware = new FurionPluginInvocationGuardMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            options,
            NullLoggerFactory.Instance);
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        context.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(
                new FurionPluginEndpointMetadata("demo"),
                new FurionPluginInvocationMetadataAttribute(),
                new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(string), ["text/event-stream"])),
            "demo"));

        await middleware.InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
    }

    /// <summary>
    /// 创建带插件归属与调用限时元数据的端点
    /// </summary>
    /// <param name="invocation">调用限时元数据</param>
    /// <param name="pluginId">插件标识，默认 demo</param>
    /// <returns>插件端点</returns>
    private static Endpoint CreateEndpoint(FurionPluginInvocationMetadataAttribute invocation, string pluginId = "demo") => new(
        static _ => Task.CompletedTask,
        new EndpointMetadataCollection(new FurionPluginEndpointMetadata(pluginId), invocation),
        pluginId);
}
