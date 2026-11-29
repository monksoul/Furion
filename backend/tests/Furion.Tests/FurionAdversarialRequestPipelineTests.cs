// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 请求完整性签名对抗边界测试
/// </summary>
/// <remarks>
/// 覆盖请求体上限逐字节边界、时间戳窗口闭区间、重复与畸形签名头、非可寻址请求体与畸形原始目标。
/// 验签管道绝不因输入异常放行或抛裸异常。
/// </remarks>
public sealed class FurionAdversarialRequestPipelineTests
{
    /// <summary>
    /// 验证请求体上限为闭区间且逐字节精确
    /// </summary>
    /// <param name="offset">相对签名上限的字节偏移</param>
    /// <param name="expectedCode">期望的稳定错误码</param>
    [Test]
    [Arguments(-1, "request.signature_invalid")]
    [Arguments(0, "request.signature_invalid")]
    [Arguments(1, "request.signature_too_large")]
    public async Task Invoke_BodyAtSignedLimitBoundary_IsInclusive(int offset, string expectedCode)
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        var body = new byte[FurionDefaults.MaxSignedBodyBytes + offset];
        PrepareHeaders(context, "token", "nonce-12345678", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        context.Request.Body = new MemoryStream(body);

        await InvokeAsync(context, new FurionOptions());

        await Assert.That(context.Response.StatusCode).IsEqualTo(expectedCode == "request.signature_too_large" ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo(expectedCode);
    }

    /// <summary>
    /// 验证请求体超限拒绝后请求体已复位
    /// </summary>
    [Test]
    public async Task Invoke_OversizedBody_LeavesRequestBodyRewound()
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        PrepareHeaders(context, "token", "nonce-12345678", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        context.Request.Body = new MemoryStream(new byte[FurionDefaults.MaxSignedBodyBytes + 1]);

        await InvokeAsync(context, new FurionOptions());

        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_too_large");
        await Assert.That(context.Request.Body.Position).IsEqualTo(0);
    }

    /// <summary>
    /// 验证时间戳窗口为闭区间且逐秒精确
    /// </summary>
    /// <param name="offsetSeconds">相对当前时刻的秒偏移</param>
    /// <param name="expectReplay">是否应判定为窗口外</param>
    [Test]
    [Arguments(-301, true)]
    [Arguments(-300, false)]
    [Arguments(300, false)]
    [Arguments(301, true)]
    public async Task Invoke_TimestampWindowBoundary_IsInclusive(long offsetSeconds, bool expectReplay)
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(20_000);
        var provider = new FixedTimeProvider(now);
        var nonces = new FurionRequestNonceStore(provider);
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        var invoked = await InvokeSignedAsync(context, "token", "body", now.ToUnixTimeSeconds() + offsetSeconds, "nonce-12345678", provider, nonces);

        if (expectReplay)
        {
            await Assert.That(invoked).IsFalse();
            await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_replay");
        }
        else
        {
            await Assert.That(invoked).IsTrue();
            await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        }
    }

    /// <summary>
    /// 验证重放窗口随选项收窄生效
    /// </summary>
    [Test]
    public async Task Invoke_CustomReplayWindow_IsHonored()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(20_000);
        var provider = new FixedTimeProvider(now);
        var options = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                SignatureReplayWindow = TimeSpan.FromSeconds(60),
            },
        };
        var nonces = new FurionRequestNonceStore(provider, options);

        var outside = CreateContext();
        SetIntegrityEndpoint(outside);
        PrepareHeaders(outside, "token", "nonce-12345678", now.ToUnixTimeSeconds() - 61);
        var outsideInvoked = await InvokeAsync(outside, options, nonces, provider);
        await Assert.That(outsideInvoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(outside)).IsEqualTo("request.signature_replay");

        var inside = CreateContext();
        SetIntegrityEndpoint(inside);
        PrepareHeaders(inside, "token", "nonce-23456789", now.ToUnixTimeSeconds() - 59);
        var insideInvoked = await InvokeAsync(inside, options, nonces, provider);
        await Assert.That(insideInvoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(inside)).IsNotEqualTo("request.signature_replay");
    }

    /// <summary>
    /// 验证随机串长度边界为逐字符精确
    /// </summary>
    /// <param name="length">随机串长度</param>
    /// <param name="expectedCode">期望的稳定错误码</param>
    [Test]
    [Arguments(7, "request.signature_missing")]
    [Arguments(8, "request.signature_invalid")]
    [Arguments(64, "request.signature_invalid")]
    [Arguments(65, "request.signature_missing")]
    public async Task Invoke_NonceLengthBoundary_IsInclusive(int length, string expectedCode)
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        PrepareHeaders(context, "token", new string('n', length), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        context.Request.Headers[FurionDefaults.RequestSignatureHeader] = "hmac-sha256=" + new string('a', 64);

        await InvokeAsync(context, new FurionOptions());

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo(expectedCode);
    }

    /// <summary>
    /// 验证重复签名头一律拒绝且绝不抛异常
    /// </summary>
    /// <param name="headerName">重复的头名</param>
    [Test]
    [Arguments("X-Furion-Timestamp")]
    [Arguments("X-Furion-Nonce")]
    [Arguments("X-Furion-Signature")]
    [Arguments("Authorization")]
    public async Task Invoke_DuplicatedSignatureHeaders_RejectedWithoutThrowing(string headerName)
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        PrepareHeaders(context, "token", "nonce-12345678", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        context.Request.Headers[headerName] = new[] { context.Request.Headers[headerName].ToString(), "duplicate" };

        await InvokeAsync(context, new FurionOptions());

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        var code = await ReadErrorCodeAsync(context);
        await Assert.That(new[] { "request.signature_missing", "request.signature_invalid" }).Contains(code);
    }

    /// <summary>
    /// 验证签名载荷覆盖原始路径与查询串
    /// </summary>
    [Test]
    public async Task Invoke_SignatureCoversRawTargetWithTraversalAndEncodedQuery()
    {
        var path = "/furion/demo/../../etc/passwd";
        var query = "?name=%00%2e%2e&filter=<script>";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var passing = CreateContext();
        passing.Request.Path = path;
        passing.Request.QueryString = new QueryString(query);
        SetIntegrityEndpoint(passing);

        var invoked = await InvokeSignedAsync(passing, "token", "body", timestamp, "nonce-12345678");

        await Assert.That(invoked).IsTrue();
        await Assert.That(passing.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);

        var tampered = CreateContext();
        tampered.Request.Path = path;
        tampered.Request.QueryString = new QueryString(query);
        SetIntegrityEndpoint(tampered);
        await InvokeSignedAsync(tampered, "token", "body", timestamp, "nonce-12345679");
        tampered.Request.QueryString = new QueryString(query + "&extra=1");

        await InvokeAsync(tampered, new FurionOptions());

        await Assert.That(await ReadErrorCodeAsync(tampered)).IsEqualTo("request.signature_invalid");
    }

    /// <summary>
    /// 验证超长路径与查询串按原始文本验签且绝不抛异常
    /// </summary>
    [Test]
    public async Task Invoke_OverlongPathVariable_HandledWithoutThrowing()
    {
        var context = CreateContext();
        context.Request.Path = "/furion/demo/" + new string('p', 8192);
        context.Request.QueryString = new QueryString("?" + new string('q', 8192) + "=" + new string('v', 8192));
        SetIntegrityEndpoint(context);

        var invoked = await InvokeSignedAsync(context, "token", "body", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "nonce-12345678");

        await Assert.That(invoked).IsTrue();
    }

    /// <summary>
    /// 验证非可寻址请求体经缓冲后验签并完整转发
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Invoke_NonSeekableBody_BufferedSignedAndForwarded(CancellationToken cancellationToken)
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        var body = new byte[256 * 1024];
        Random.Shared.NextBytes(body);
        context.Request.Body = new TestHelpers.NonSeekableStream(new MemoryStream(body));
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nonce = "nonce-12345678";
        var bodyHash = Convert.ToHexStringLower(SHA256.HashData(body));
        context.Request.Headers.Authorization = "Bearer token";
        context.Request.Headers[FurionDefaults.RequestSignatureTimestampHeader] = timestamp.ToString(CultureInfo.InvariantCulture);
        context.Request.Headers[FurionDefaults.RequestSignatureNonceHeader] = nonce;
        context.Request.Headers[FurionDefaults.RequestSignatureHeader] = Signature("token", timestamp.ToString(CultureInfo.InvariantCulture), nonce, context, bodyHash);
        byte[]? forwarded = null;
        var middleware = new FurionRequestSignatureMiddleware(async next =>
        {
            using var buffer = new MemoryStream();
            await next.Request.Body.CopyToAsync(buffer, cancellationToken);
            forwarded = buffer.ToArray();
        });

        await middleware.InvokeAsync(context, new FurionOptions(), new FurionRequestNonceStore());

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(forwarded).IsEquivalentTo(body, CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证已取消请求令牌下验签如实抛出取消而不吞掉
    /// </summary>
    [Test]
    public async Task Invoke_CanceledRequestToken_PropagatesCancellation()
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        PrepareHeaders(context, "token", "nonce-12345678", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        context.Request.Body = new MemoryStream(new byte[512 * 1024]);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        context.RequestAborted = canceled.Token;

        await Assert.That(() => InvokeAsync(context, new FurionOptions())).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证空参数与空链式参数校验
    /// </summary>
    [Test]
    public async Task Middleware_InvalidConstruction_Throws()
    {
        var exception = (await Assert.That(() => new FurionRequestSignatureMiddleware(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("next");
    }

    /// <summary>
    /// 构建请求上下文
    /// </summary>
    /// <returns>请求上下文</returns>
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext
        {
            RequestServices = FurionTestAuthentication.CreateServices(),
        };
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>
    /// 标记请求完整性端点
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private static void SetIntegrityEndpoint(HttpContext context) => context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new FurionRequestSignatureMetadata()), "integrity"));

    /// <summary>
    /// 写入未签名请求的基础头
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="token">令牌</param>
    /// <param name="nonce">随机串</param>
    /// <param name="timestamp">时间戳</param>
    private static void PrepareHeaders(DefaultHttpContext context, string token, string nonce, long timestamp)
    {
        context.Request.Headers.Authorization = "Bearer " + token;
        context.Request.Headers[FurionDefaults.RequestSignatureTimestampHeader] = timestamp.ToString(CultureInfo.InvariantCulture);
        context.Request.Headers[FurionDefaults.RequestSignatureNonceHeader] = nonce;
        context.Request.Headers[FurionDefaults.RequestSignatureHeader] = "hmac-sha256=" + new string('a', 64);
    }

    /// <summary>
    /// 按规范化载荷为请求签名并执行验签
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="token">签名令牌</param>
    /// <param name="body">请求体</param>
    /// <param name="timestamp">时间戳</param>
    /// <param name="nonce">一次性随机串</param>
    /// <param name="provider">时钟</param>
    /// <param name="nonces">随机串记录</param>
    /// <returns>是否续行</returns>
    private static Task<bool> InvokeSignedAsync(DefaultHttpContext context, string token, string body, long timestamp, string nonce, TimeProvider? provider = null, FurionRequestNonceStore? nonces = null)
    {
        var timestampText = timestamp.ToString(CultureInfo.InvariantCulture);
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.Headers.Authorization = "Bearer " + token;
        context.Request.Headers[FurionDefaults.RequestSignatureTimestampHeader] = timestampText;
        context.Request.Headers[FurionDefaults.RequestSignatureNonceHeader] = nonce;
        context.Request.Headers[FurionDefaults.RequestSignatureHeader] = Signature(token, timestampText, nonce, context, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body))));
        return InvokeAsync(context, new FurionOptions(), nonces, provider);
    }

    /// <summary>
    /// 计算规范载荷签名
    /// </summary>
    /// <param name="token">签名令牌</param>
    /// <param name="timestampText">时间戳文本</param>
    /// <param name="nonce">一次性随机串</param>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="bodyHash">请求体摘要</param>
    /// <returns>签名头取值</returns>
    private static string Signature(string token, string timestampText, string nonce, HttpContext context, string bodyHash)
    {
        var path = context.Request.Path.Value + context.Request.QueryString.Value;
        var tenant = context.Request.Headers.TryGetValue(FurionDefaults.TenantHeaderName, out var tenantValues) ? tenantValues.ToString() : string.Empty;
        var payload = timestampText + "\n" + nonce + "\n" + context.Request.Method + "\n" + context.Request.Host.Value + "\n" + tenant + "\n" + (context.Request.ContentType ?? string.Empty) + "\n" + path + "\n" + bodyHash;
        return FurionDefaults.RequestSignaturePrefix + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(payload)));
    }

    /// <summary>
    /// 执行完整性中间件
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="options">大脑配置</param>
    /// <param name="nonces">随机串记录</param>
    /// <param name="provider">时钟</param>
    /// <returns>是否续行</returns>
    private static async Task<bool> InvokeAsync(DefaultHttpContext context, FurionOptions options, FurionRequestNonceStore? nonces = null, TimeProvider? provider = null)
    {
        var invoked = false;
        var middleware = new FurionRequestSignatureMiddleware(_ => { invoked = true; return Task.CompletedTask; }, provider);
        await middleware.InvokeAsync(context, options, nonces ?? new FurionRequestNonceStore(provider));
        return invoked;
    }

    /// <summary>
    /// 读取响应稳定错误码
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>稳定错误码</returns>
    private static async Task<string> ReadErrorCodeAsync(DefaultHttpContext context, CancellationToken cancellationToken = default)
    {
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: cancellationToken);
        return document.RootElement.GetProperty("code").GetString()!;
    }

    /// <summary>
    /// 固定时钟假件
    /// </summary>
    /// <remarks>
    /// 继承 TimeProvider，GetUtcNow 永远返回构造传入的固定时间。
    /// 让时间相关判定不随真实挂钟漂移。
    /// </remarks>
    /// <param name="utcNow">固定当前时间</param>
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
