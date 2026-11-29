// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 插件 HTTP 重试处理器的测试集合
/// </summary>
/// <remarks>
/// 覆盖空参数校验、成功不重试、瞬态失败重试、非幂等不重试、重试耗尽、请求体重放与取消透传。
/// 用例用假传输排定响应与异常，断言调用次数与请求体是否重放，不发起真实网络请求。
/// </remarks>
public sealed class FurionPluginCallRetryHandlerTests : IDisposable
{
    /// <summary>
    /// 验证空参数被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NullArgs_Throw(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => new FurionPluginCallRetryHandler(null!, new FurionPluginCallKey())).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("options");
        var handler = CreateHandler();

        var exception3 = (await Assert.That(async () => await Client(handler).SendAsync(null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("request");
    }

    /// <summary>
    /// 验证取消令牌透传中止重试
    /// </summary>
    [Test]
    public async Task CanceledToken_StopsRetries()
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var handler = CreateHandler(counting);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var exception = await FurionExceptionCapture.CaptureAsync(() => Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cts.Token));

        await Assert.That(exception).IsAssignableTo<OperationCanceledException>();
        await Assert.That(counting.Calls < 2).IsTrue();
    }

    /// <summary>
    /// 验证成功不重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Success_NoRetry(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = CreateHandler(counting);

        using var response = await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(counting.Calls).IsEqualTo(1);
    }

    /// <summary>
    /// 验证幂等方法瞬态失败后重试成功
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TransientStatus_Idempotent_RetriesThenSucceeds(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = CreateHandler(counting);

        using var response = await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(counting.Calls).IsEqualTo(2);
    }

    /// <summary>
    /// 验证非幂等方法瞬态失败不重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TransientStatus_NonIdempotent_NoRetry(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var handler = CreateHandler(counting);

        using var response = await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Post, "http://localhost/x"), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(counting.Calls).IsEqualTo(1);
    }

    /// <summary>
    /// 验证重试耗尽后返回最后响应
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TransientStatus_RetriesExhausted_ReturnsLastResponse(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.RequestTimeout));
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.BadGateway));
        var handler = CreateHandler(counting, retryCount: 2);

        using var response = await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        await Assert.That(counting.Calls).IsEqualTo(3);
    }

    /// <summary>
    /// 验证网络异常幂等重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NetworkFailure_Idempotent_Retries(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Failures.Enqueue(new HttpRequestException("boom"));
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = CreateHandler(counting);

        using var response = await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Put, "http://localhost/x"), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(counting.Calls).IsEqualTo(2);
    }

    /// <summary>
    /// 验证网络异常非幂等与耗尽行为
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NetworkFailure_NonIdempotentAndExhausted_Propagates(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Failures.Enqueue(new HttpRequestException("boom"));
        var handler = CreateHandler(counting);

        await Assert.That(async () => await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Post, "http://localhost/x"), cancellationToken)).ThrowsExactly<HttpRequestException>();
        await Assert.That(counting.Calls).IsEqualTo(1);

        var exhausted = new CountingHandler();
        exhausted.Failures.Enqueue(new HttpRequestException("a"));
        exhausted.Failures.Enqueue(new HttpRequestException("b"));
        exhausted.Failures.Enqueue(new HttpRequestException("c"));
        var handler2 = CreateHandler(exhausted, retryCount: 2);
        await Assert.That(async () => await Client(handler2).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cancellationToken)).ThrowsExactly<HttpRequestException>();
        await Assert.That(exhausted.Calls).IsEqualTo(3);
    }

    /// <summary>
    /// 验证取消令牌透传且取消不产生重试尝试
    /// </summary>
    [Test]
    public async Task Cancellation_Propagates()
    {
        var counting = new CountingHandler();
        counting.Failures.Enqueue(new TaskCanceledException());
        var handler = CreateHandler(counting);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cts.Token)).Throws<OperationCanceledException>();
        await Assert.That(counting.Calls <= 1).IsTrue();
    }

    /// <summary>
    /// 验证非调用方取消的超时异常按瞬态失败重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Timeout_Retries(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Failures.Enqueue(new TaskCanceledException());
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = CreateHandler(counting);

        using var response = await Client(handler).GetAsync("http://localhost/x", cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(counting.Calls).IsEqualTo(2);
    }

    /// <summary>
    /// 验证请求体缓冲后重试可重放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Content_Buffered_ForRetry(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = CreateHandler(counting);
        using var request = new HttpRequestMessage(HttpMethod.Put, "http://localhost/x") { Content = new StringContent("payload", Encoding.UTF8, "text/plain") };

        using var response = await Client(handler).SendAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(counting.Calls).IsEqualTo(2);
        await Assert.That(counting.Bodies).IsEquivalentTo(["payload", "payload"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证零重试配置不重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RetryCountZero_NoRetry(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.GatewayTimeout));
        var handler = CreateHandler(counting, retryCount: 0);

        using var response = await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.GatewayTimeout);
        await Assert.That(counting.Calls).IsEqualTo(1);
    }

    /// <summary>
    /// 验证正数重试间隔执行等待
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PositiveRetryDelay_WaitsBetweenAttempts(CancellationToken cancellationToken)
    {
        var counting = new CountingHandler();
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        counting.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = new FurionPluginCallRetryHandler(new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientRetryCount = 1,
                EndpointClientRetryDelay = TimeSpan.FromMilliseconds(1),
            },
        }, new FurionPluginCallKey())
        { InnerHandler = counting };

        using var response = await Client(handler).SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/x"), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(counting.Calls).IsEqualTo(2);
    }

    /// <summary>
    /// 测试期间创建的客户端，释放时一起关闭
    /// </summary>
    private readonly List<HttpClient> _clients = [];

    /// <summary>
    /// 创建受管客户端
    /// </summary>
    /// <param name="handler">消息处理器</param>
    /// <returns>客户端</returns>
    private HttpClient Client(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        _clients.Add(client);
        return client;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }

    /// <summary>
    /// 构造重试处理器
    /// </summary>
    /// <param name="inner">内部处理器</param>
    /// <param name="retryCount">重试次数，默认 3</param>
    /// <returns>重试处理器</returns>
    private static FurionPluginCallRetryHandler CreateHandler(HttpMessageHandler? inner = null, int retryCount = 3) => new(new FurionOptions
    {
        PluginCall = new FurionPluginCallOptions
        {
            EndpointClientRetryCount = retryCount,
            EndpointClientRetryDelay = TimeSpan.Zero,
        },
    }, new FurionPluginCallKey())
    { InnerHandler = inner ?? new CountingHandler() };

    /// <summary>
    /// 测试用消息处理器，统计调用次数并排定响应
    /// </summary>
    /// <remarks>
    /// 替换真实传输，SendAsync 每次调用把 Calls 加一并记录请求体。
    /// Failures 队列非空就抛异常，否则从 Responses 队列取响应返回。
    /// 测试读 Calls 与 Bodies 断言重试次数与请求体是否重放。
    /// </remarks>
    private sealed class CountingHandler : HttpMessageHandler
    {
        /// <summary>
        /// 调用次数
        /// </summary>
        public int Calls { get; private set; }

        /// <summary>
        /// 响应队列
        /// </summary>
        public Queue<HttpResponseMessage> Responses { get; } = new();

        /// <summary>
        /// 失败队列
        /// </summary>
        public Queue<Exception> Failures { get; } = new();

        /// <summary>
        /// 每次调用的请求体
        /// </summary>
        public List<string> Bodies { get; } = [];

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            if (Failures.Count > 0)
            {
                throw Failures.Dequeue();
            }

            return Responses.Dequeue();
        }
    }
}
