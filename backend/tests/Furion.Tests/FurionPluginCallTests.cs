// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件互调验签的测试集合
/// </summary>
/// <remarks>
/// 验签决策矩阵全覆盖，含缺头、畸形、超窗、超深、超体、重放与伪造。
/// 还覆盖调用方清单与已验证调用方写入当前请求。
/// 用例直接构造 HTTP 上下文调用中间件，假时间源固定当前时间。
/// </remarks>
public sealed class FurionPluginCallTests
{
    /// <summary>
    /// 当前时间秒
    /// </summary>
    private const long NowSeconds = 1_700_000_000;

    /// <summary>
    /// 验证未携带互调头的插件路由照常放行且无已验证调用方
    /// </summary>
    [Test]
    public async Task Invoke_NoInteropHeaders_PassesWithoutCaller()
    {
        var context = CreateContext("/furion/demo/orders");

        var (invoked, feature) = await InvokeAsync(context, NewKey());

        await Assert.That(invoked).IsTrue();
        await Assert.That(feature).IsNull();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
    }

    /// <summary>
    /// 验证非插件路由携带互调头时原样放行
    /// </summary>
    [Test]
    public async Task Invoke_NonInteropRouteWithHeaders_PassesThrough()
    {
        var context = CreateContext("/host/orders");
        context.Request.Headers[FurionDefaults.PluginCallCallerHeader] = "alpha";

        var (invoked, feature) = await InvokeAsync(context, NewKey());

        await Assert.That(invoked).IsTrue();
        await Assert.That(feature).IsNull();
    }

    /// <summary>
    /// 验证互调头不完整即拒绝
    /// </summary>
    /// <param name="present">唯一携带的互调头名</param>
    [Test]
    [Arguments(FurionDefaults.PluginCallCallerHeader)]
    [Arguments(FurionDefaults.PluginCallTimestampHeader)]
    [Arguments(FurionDefaults.PluginCallNonceHeader)]
    [Arguments(FurionDefaults.PluginCallSignatureHeader)]
    [Arguments(FurionDefaults.PluginCallDepthHeader)]
    public async Task Invoke_IncompleteInteropHeaders_Rejects(string present)
    {
        var context = CreateContext("/furion/demo/orders");
        context.Request.Headers[present] = "alpha";

        var (invoked, feature) = await InvokeAsync(context, NewKey());

        await Assert.That(invoked).IsFalse();
        await Assert.That(feature).IsNull();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_missing");
    }

    /// <summary>
    /// 验证互调请求被拒时记录安全拒绝指标
    /// </summary>
    [Test]
    public async Task Invoke_Rejected_RecordsSecurityDeniedMetric()
    {
        var reasons = new List<string>();
        using var listener = TestHelpers.AttachCounterListener("furion.security.denied", [], reasons);
        var context = CreateContext("/furion/demo/orders");
        context.Request.Headers[FurionDefaults.PluginCallCallerHeader] = "alpha";

        var (invoked, feature) = await InvokeAsync(context, NewKey());

        await Assert.That(invoked).IsFalse();
        await Assert.That(feature).IsNull();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(reasons.ToArray()).Contains("call_missing");
    }

    /// <summary>
    /// 验证畸形互调头即拒绝
    /// </summary>
    [Test]
    public async Task Invoke_MalformedInteropHeaders_Rejects()
    {
        var signature = FurionDefaults.PluginCallSignaturePrefix + new string('a', 64);
        var cases = new (string Caller, string Timestamp, string Depth, string Nonce, string Signature)[]
        {
            ("Alpha", "1700000000", "1", "00112233445566778899aabbccddeeff", signature),
            ("alpha", "abc", "1", "00112233445566778899aabbccddeeff", signature),
            ("alpha", "1700000000", "abc", "00112233445566778899aabbccddeeff", signature),
            ("alpha", "1700000000", "-1", "00112233445566778899aabbccddeeff", signature),
            ("alpha", "1700000000", "1", "short", signature),
            ("alpha", "1700000000", "1", "00112233445566778899aabbccddeeff", FurionDefaults.PluginCallSignaturePrefix + "ab"),
            ("alpha", "1700000000", "1", "00112233445566778899aabbccddeeff", "hmac-sha256=" + new string('a', 64))
        };
        foreach (var (caller, timestamp, depth, nonce, headerSignature) in cases)
        {
            var context = CreateContext("/furion/demo/orders");
            SetHeaders(context, caller, null, depth, timestamp, nonce, headerSignature);

            var (invoked, feature) = await InvokeAsync(context, NewKey());

            await Assert.That(invoked).IsFalse();
            await Assert.That(feature).IsNull();
            await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
            await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_missing");
        }
    }

    /// <summary>
    /// 验证超出防重放窗口的时间戳被拒
    /// </summary>
    /// <param name="offsetSeconds">相对当前时间的偏移秒数</param>
    [Test]
    [Arguments(-301)]
    [Arguments(301)]
    public async Task Invoke_OutOfWindow_Rejects(long offsetSeconds)
    {
        var context = CreateContext("/furion/demo/orders");
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, 1, string.Empty, NowSeconds + offsetSeconds);

        var (invoked, feature) = await InvokeAsync(context, key);

        await Assert.That(invoked).IsFalse();
        await Assert.That(feature).IsNull();
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_replay");
    }

    /// <summary>
    /// 验证调用链深度超限被拒
    /// </summary>
    [Test]
    public async Task Invoke_DepthOverLimit_Rejects()
    {
        var context = CreateContext("/furion/demo/orders");
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, FurionDefaults.MaxPluginCallDepth + 1, string.Empty, NowSeconds);

        var (invoked, feature) = await InvokeAsync(context, key);

        await Assert.That(invoked).IsFalse();
        await Assert.That(feature).IsNull();
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_depth_exceeded");
    }

    /// <summary>
    /// 验证深度在配置上限内放行并写入调用深度
    /// </summary>
    [Test]
    public async Task Invoke_DepthWithinConfiguredLimit_Passes()
    {
        var context = CreateContext("/furion/demo/orders");
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, 2, string.Empty, NowSeconds);
        var depth = new FurionPluginCallDepth();
        var observed = 0;

        var (invoked, feature) = await InvokeAsync(context, key, new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                MaxDepth = 2
            }
        }, depth: depth, onNext: _ => observed = depth.Current);

        await Assert.That(invoked).IsTrue();
        await Assert.That(feature!.CallerPluginId).IsEqualTo("alpha");
        await Assert.That(observed).IsEqualTo(2);
        await Assert.That(depth.Current).IsEqualTo(0);
    }

    /// <summary>
    /// 验证伪造深度头因签名不符被拒
    /// </summary>
    [Test]
    public async Task Invoke_ForgedDepth_Rejects()
    {
        var context = CreateContext("/furion/demo/orders");
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, 1, string.Empty, NowSeconds);
        context.Request.Headers[FurionDefaults.PluginCallDepthHeader] = "2";

        var (invoked, feature) = await InvokeAsync(context, key);

        await Assert.That(invoked).IsFalse();
        await Assert.That(feature).IsNull();
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_invalid");
    }

    /// <summary>
    /// 验证请求体超限被拒
    /// </summary>
    [Test]
    public async Task Invoke_OversizedBody_Rejects()
    {
        var context = CreateContext("/furion/demo/orders");
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, 1, string.Empty, NowSeconds);
        context.Request.Body = new MemoryStream(new byte[FurionDefaults.MaxSignedBodyBytes + 1]);

        var (invoked, _) = await InvokeAsync(context, key);

        await Assert.That(invoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_too_large");
    }

    /// <summary>
    /// 验证请求体或调用方被篡改即签名不符
    /// </summary>
    [Test]
    public async Task Invoke_TamperedRequest_Rejects()
    {
        var key = NewKey();
        var tamperedBody = CreateContext("/furion/demo/orders");
        await SignAsync(tamperedBody, key, "alpha", null, 1, "original", NowSeconds);
        tamperedBody.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("forged"));

        await Assert.That((await InvokeAsync(tamperedBody, key)).Invoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(tamperedBody)).IsEqualTo("request.plugin_call_invalid");

        var tamperedCaller = CreateContext("/furion/demo/orders");
        await SignAsync(tamperedCaller, key, "alpha", null, 1, string.Empty, NowSeconds);
        tamperedCaller.Request.Headers[FurionDefaults.PluginCallCallerHeader] = "beta";

        await Assert.That((await InvokeAsync(tamperedCaller, key)).Invoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(tamperedCaller)).IsEqualTo("request.plugin_call_invalid");
    }

    /// <summary>
    /// 验证随机串重复使用被拒
    /// </summary>
    [Test]
    public async Task Invoke_ReusedNonce_Rejects()
    {
        var key = NewKey();
        var nonce = FurionPluginCallProtocol.CreateNonce();
        var nonces = new FurionRequestNonceStore();
        var first = CreateContext("/furion/demo/orders");
        await SignAsync(first, key, "alpha", null, 1, string.Empty, NowSeconds, nonce);
        var second = CreateContext("/furion/demo/orders");
        await SignAsync(second, key, "alpha", null, 1, string.Empty, NowSeconds, nonce);

        await Assert.That((await InvokeAsync(first, key, nonces: nonces)).Invoked).IsTrue();
        await Assert.That((await InvokeAsync(second, key, nonces: nonces)).Invoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(second)).IsEqualTo("request.plugin_call_replay");
    }

    /// <summary>
    /// 验证合法签名放行且写入已验证调用方与租户并复位请求体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Invoke_ValidSignature_SetsVerifiedCaller(CancellationToken cancellationToken)
    {
        var context = CreateContext("/furion/demo/orders");
        context.Request.QueryString = new QueryString("?a=1");
        var key = NewKey();
        await SignAsync(context, key, "alpha", "acme", 3, "signed body", NowSeconds);
        string? readBody = null;
        var depth = new FurionPluginCallDepth();
        var observed = 0;

        var middleware = new FurionPluginCallSignatureMiddleware(
            async next =>
            {
                observed = depth.Current;
                using var reader = new StreamReader(next.Request.Body, Encoding.UTF8);
                readBody = await reader.ReadToEndAsync(cancellationToken);
            },
            new MutableTimeProvider(DateTimeOffset.FromUnixTimeSeconds(NowSeconds)));
        await middleware.InvokeAsync(context, key, new FurionRequestNonceStore(), depth, new FurionOptions());

        await Assert.That(readBody).IsEqualTo("signed body");
        var feature = context.Features.Get<IFurionPluginCallerFeature>();
        await Assert.That(feature!.CallerPluginId).IsEqualTo("alpha");
        await Assert.That(feature.TenantId).IsEqualTo("acme");
        await Assert.That(observed).IsEqualTo(3);
        await Assert.That(depth.Current).IsEqualTo(0);
    }

    /// <summary>
    /// 验证强制插件调用端点缺互调头即拒绝
    /// </summary>
    [Test]
    public async Task Invoke_ForcedEndpointMissingHeaders_Rejects()
    {
        var context = CreateContext("/furion/demo/orders");
        SetEndpointMetadata(context, new FurionPluginEndpointMetadata("demo", InteropOnly: true));

        var (invoked, _) = await InvokeAsync(context, NewKey());

        await Assert.That(invoked).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_missing");
    }

    /// <summary>
    /// 验证强制调用在无路由前缀的运行期映射路径下同样生效
    /// </summary>
    [Test]
    public async Task Invoke_ForcedEndpointWithoutRoutePrefix_Rejects()
    {
        var context = CreateContext("/mapped/orders");
        SetEndpointMetadata(context, new FurionPluginEndpointMetadata("demo", InteropOnly: true));

        var (invoked, _) = await InvokeAsync(context, NewKey());

        await Assert.That(invoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_missing");
    }

    /// <summary>
    /// 验证调用方清单外的一律拒绝
    /// </summary>
    [Test]
    public async Task Invoke_CallerOutsideDeclaredList_Rejects()
    {
        var context = CreateContext("/furion/demo/orders");
        SetEndpointMetadata(context, new FurionPluginEndpointMetadata("demo", InteropCallers: ["beta", "gamma"]));
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, 1, string.Empty, NowSeconds);

        var (invoked, feature) = await InvokeAsync(context, key);

        await Assert.That(invoked).IsFalse();
        await Assert.That(feature).IsNull();
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_denied");
    }

    /// <summary>
    /// 验证调用方清单内的一律放行
    /// </summary>
    [Test]
    public async Task Invoke_CallerInsideDeclaredList_Passes()
    {
        var context = CreateContext("/furion/demo/orders");
        SetEndpointMetadata(context, new FurionPluginEndpointMetadata("demo", InteropCallers: ["beta", "alpha"]));
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, 1, string.Empty, NowSeconds);

        var (invoked, feature) = await InvokeAsync(context, key);

        await Assert.That(invoked).IsTrue();
        await Assert.That(feature!.CallerPluginId).IsEqualTo("alpha");
    }

    /// <summary>
    /// 验证请求没有租户时已验证调用方的租户为空
    /// </summary>
    [Test]
    public async Task Invoke_NoTenant_SetsNullTenant()
    {
        var context = CreateContext("/furion/demo/orders");
        var key = NewKey();
        await SignAsync(context, key, "alpha", null, 1, string.Empty, NowSeconds);

        var (invoked, feature) = await InvokeAsync(context, key);

        await Assert.That(invoked).IsTrue();
        await Assert.That(feature!.TenantId).IsNull();
    }

    /// <summary>
    /// 验证空参数逐一抛出参数异常
    /// </summary>
    [Test]
    public async Task Invoke_NullArguments_Throws()
    {
        var middleware = new FurionPluginCallSignatureMiddleware(static _ => Task.CompletedTask);
        var key = NewKey();
        var nonces = new FurionRequestNonceStore();
        var depth = new FurionPluginCallDepth();
        var options = new FurionOptions();

        var exception = (await Assert.That(() => middleware.InvokeAsync(null!, key, nonces, depth, options)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("context");
        var exception2 = (await Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), null!, nonces, depth, options)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("key");
        var exception3 = (await Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), key, null!, depth, options)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("nonces");
        var exception5 = (await Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), key, nonces, null!, options)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("depth");
        var exception6 = (await Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), key, nonces, depth, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception6.ParamName).IsEqualTo("options");
    }

    /// <summary>
    /// 验证空请求体摘要固定为空串 SHA-256
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Protocol_EmptyBodyDigest_MatchesEmptyStringHash(CancellationToken cancellationToken)
    {
        await Assert.That(FurionPluginCallProtocol.EmptyBodySha256).IsEqualTo("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
        await Assert.That(await FurionPluginCallProtocol.ComputeBodySha256Async(null, FurionDefaults.MaxSignedBodyBytes, cancellationToken)).IsEqualTo(FurionPluginCallProtocol.EmptyBodySha256);
        await Assert.That(await FurionPluginCallProtocol.ComputeBodySha256Async(new StringContent(string.Empty), FurionDefaults.MaxSignedBodyBytes, cancellationToken)).IsEqualTo(FurionPluginCallProtocol.EmptyBodySha256);
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData([]))).IsEqualTo(FurionPluginCallProtocol.EmptyBodySha256);
    }

    /// <summary>
    /// 验证请求体摘要与一次性随机串
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Protocol_BodyDigestAndNonce(CancellationToken cancellationToken)
    {
        var first = await FurionPluginCallProtocol.ComputeBodySha256Async(new StringContent("furion"), FurionDefaults.MaxSignedBodyBytes, cancellationToken);
        var second = await FurionPluginCallProtocol.ComputeBodySha256Async(new StringContent("furion"), FurionDefaults.MaxSignedBodyBytes, cancellationToken);
        var nonce = FurionPluginCallProtocol.CreateNonce();

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).Length().IsEqualTo(64);
        await Assert.That(nonce).Length().IsEqualTo(FurionDefaults.PluginCallNonceBytes * 2);
        await Assert.That(FurionPluginCallProtocol.CreateNonce()).IsNotEqualTo(nonce);
        await Assert.That(FurionPluginCallProtocol.CreateTimestamp(new MutableTimeProvider(DateTimeOffset.FromUnixTimeSeconds(NowSeconds)))).IsEqualTo("1700000000");
        await Assert.That(FurionPluginCallProtocol.IsValidTargetPluginId("demo-plugin")).IsTrue();
        await Assert.That(FurionPluginCallProtocol.IsValidTargetPluginId("demo/../other")).IsFalse();
    }

    /// <summary>
    /// 验证出站请求体超过上限抛端点异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Protocol_OutboundBodyTooLarge_ThrowsEndpointException(CancellationToken cancellationToken)
    {
        var oversized = new ByteArrayContent(new byte[17]);

        var exception = (await Assert.That(async () => await
            FurionPluginCallProtocol.ComputeBodySha256Async(oversized, 16, cancellationToken)).ThrowsExactly<FurionPluginEndpointException>())!;

        await Assert.That(exception.Code).IsEqualTo("endpoint.body_too_large");
    }

    /// <summary>
    /// 验证规范化载荷逐行拼接
    /// </summary>
    [Test]
    public async Task Protocol_Payload_IsLineDelimited()
    {
        var payload = FurionPluginCallProtocol.BuildPayload("alpha", "acme", "1", "1700000000", "nonce", "GET", "/furion/beta/x?a=1", FurionPluginCallProtocol.EmptyBodySha256);

        await Assert.That(payload).IsEqualTo("alpha\nacme\n1\n1700000000\nnonce\nGET\n/furion/beta/x?a=1\n" + FurionPluginCallProtocol.EmptyBodySha256);
    }

    /// <summary>
    /// 验证每个进程的互调密钥不同且按调用方派生
    /// </summary>
    [Test]
    public async Task Key_DerivesPerCallerSignature()
    {
        var first = NewKey();
        var second = NewKey();
        const string payload = "canonical";

        var alpha = first.Sign("alpha", payload);
        await Assert.That(alpha).StartsWith(FurionDefaults.PluginCallSignaturePrefix);
        await Assert.That(first.Sign("beta", payload)).IsNotEqualTo(alpha);
        await Assert.That(second.Sign("alpha", payload)).IsNotEqualTo(alpha);
        await Assert.That(first.Verify("alpha", payload, alpha)).IsTrue();
        await Assert.That(first.Verify("beta", payload, alpha)).IsFalse();
        await Assert.That(second.Verify("alpha", payload, alpha)).IsFalse();
    }

    /// <summary>
    /// 验证互调深度作用域还原与幂等
    /// </summary>
    [Test]
    public async Task Depth_ScopeRestoresAndIsIdempotent()
    {
        var depth = new FurionPluginCallDepth();
        await Assert.That(depth.Current).IsEqualTo(0);

        var outer = depth.Enter(2);
        await Assert.That(depth.Current).IsEqualTo(2);
        var inner = depth.Enter(5);
        await Assert.That(depth.Current).IsEqualTo(5);
        inner.Dispose();
        inner.Dispose();
        await Assert.That(depth.Current).IsEqualTo(2);
        outer.Dispose();
        await Assert.That(depth.Current).IsEqualTo(0);
    }

    /// <summary>
    /// 验证自调错误码与参数
    /// </summary>
    [Test]
    public async Task InteropException_SelfCall_CarriesCode()
    {
        var exception = FurionPluginCallException.SelfCall("alpha");

        await Assert.That(exception.Code).IsEqualTo("plugin_call.self_call");
        await Assert.That(exception.Message).Contains("alpha");
    }

    /// <summary>
    /// 创建互调密钥
    /// </summary>
    /// <returns>互调密钥</returns>
    private static FurionPluginCallKey NewKey() => new();

    /// <summary>
    /// 构建请求上下文
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <returns>请求上下文</returns>
    private static DefaultHttpContext CreateContext(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>
    /// 标记端点互调元数据
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="metadata">插件端点元数据</param>
    private static void SetEndpointMetadata(HttpContext context, FurionPluginEndpointMetadata metadata)
        => context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(metadata), "interop"));

    /// <summary>
    /// 写入互调头
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方标识</param>
    /// <param name="tenant">租户</param>
    /// <param name="depth">调用深度</param>
    /// <param name="timestamp">请求时间戳</param>
    /// <param name="nonce">请求随机数</param>
    /// <param name="signature">请求签名</param>
    private static void SetHeaders(DefaultHttpContext context, string caller, string? tenant, string depth, string timestamp, string nonce, string signature)
    {
        context.Request.Headers[FurionDefaults.PluginCallCallerHeader] = caller;
        context.Request.Headers[FurionDefaults.PluginCallDepthHeader] = depth;
        context.Request.Headers[FurionDefaults.PluginCallTimestampHeader] = timestamp;
        context.Request.Headers[FurionDefaults.PluginCallNonceHeader] = nonce;
        context.Request.Headers[FurionDefaults.PluginCallSignatureHeader] = signature;
        if (tenant is not null)
        {
            context.Request.Headers[FurionDefaults.TenantHeaderName] = tenant;
        }
    }

    /// <summary>
    /// 按规范化载荷为请求签名
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="key">签名密钥</param>
    /// <param name="caller">调用方标识</param>
    /// <param name="tenant">租户</param>
    /// <param name="depth">调用深度</param>
    /// <param name="body">请求正文</param>
    /// <param name="timestamp">请求时间戳</param>
    /// <param name="nonce">请求随机数</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task SignAsync(DefaultHttpContext context, FurionPluginCallKey key, string caller, string? tenant, int depth, string body, long timestamp, string? nonce = null, CancellationToken cancellationToken = default)
    {
        var token = nonce ?? FurionPluginCallProtocol.CreateNonce();
        var path = context.Request.PathBase.ToUriComponent() + context.Request.Path.ToUriComponent() + context.Request.QueryString.Value;
        var bodyHash = body.Length == 0
            ? FurionPluginCallProtocol.EmptyBodySha256
            : await FurionPluginCallProtocol.ComputeBodySha256Async(new StringContent(body, Encoding.UTF8), FurionDefaults.MaxSignedBodyBytes, cancellationToken);
        var depthText = depth.ToString(CultureInfo.InvariantCulture);
        var timestampText = timestamp.ToString(CultureInfo.InvariantCulture);
        var payload = FurionPluginCallProtocol.BuildPayload(caller, tenant ?? string.Empty, depthText, timestampText, token, context.Request.Method, path, bodyHash);
        SetHeaders(context, caller, tenant, depthText, timestampText, token, key.Sign(caller, payload));
        if (body.Length > 0)
        {
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        }
    }

    /// <summary>
    /// 执行互调验签中间件
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="key">签名密钥</param>
    /// <param name="options">测试选项，默认空</param>
    /// <param name="nonces">随机数存储，默认空</param>
    /// <param name="depth">调用深度，默认空</param>
    /// <param name="onNext">后续中间件，默认空</param>
    /// <returns>是否调用后续中间件与已验证调用方</returns>
    private static async Task<(bool Invoked, IFurionPluginCallerFeature? Feature)> InvokeAsync(DefaultHttpContext context, FurionPluginCallKey key, FurionOptions? options = null, FurionRequestNonceStore? nonces = null, FurionPluginCallDepth? depth = null, Action<HttpContext>? onNext = null)
    {
        var invoked = false;
        var middleware = new FurionPluginCallSignatureMiddleware(
            next =>
            {
                invoked = true;
                onNext?.Invoke(next);
                return Task.CompletedTask;
            },
            new MutableTimeProvider(DateTimeOffset.FromUnixTimeSeconds(NowSeconds)));
        await middleware.InvokeAsync(context, key, nonces ?? new FurionRequestNonceStore(), depth ?? new FurionPluginCallDepth(), options ?? new FurionOptions());
        return (invoked, context.Features.Get<IFurionPluginCallerFeature>());
    }

    /// <summary>
    /// 读取响应稳定错误码
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>稳定错误码</returns>
    private static async Task<string> ReadErrorCodeAsync(DefaultHttpContext context, CancellationToken cancellationToken = default)
    {
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: cancellationToken);
        return document.RootElement.GetProperty("code").GetString()!;
    }
}
