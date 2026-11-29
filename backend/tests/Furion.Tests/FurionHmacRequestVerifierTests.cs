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
/// 请求签名与插件互调验签的公共载荷矩阵测试
/// </summary>
/// <remarks>
/// 两套协议共用同一份校验机械，但头名、随机串规则、窗口来源、载荷字段顺序与错误码保持冻结。
/// 每个场景同时驱动两个中间件，抽象后两套协议的线上格式都必须保持不变。
/// </remarks>
public sealed class FurionHmacRequestVerifierTests
{
    /// <summary>
    /// 固定当前时间
    /// </summary>
    private const long NowSeconds = 1700000000;

    /// <summary>
    /// 公共载荷矩阵，同一场景在两套协议下各自返回自己的稳定错误码
    /// </summary>
    /// <param name="scenario">场景</param>
    /// <param name="requestCode">请求签名协议期望错误码</param>
    /// <param name="pluginCode">插件互调协议期望错误码</param>
    /// <param name="statusCode">期望 HTTP 状态码</param>
    [Test]
    [Arguments("missing", "request.signature_missing", "request.plugin_call_missing", 401)]
    [Arguments("malformed-nonce", "request.signature_missing", "request.plugin_call_missing", 401)]
    [Arguments("truncated-signature", "request.signature_missing", "request.plugin_call_missing", 401)]
    [Arguments("out-of-window", "request.signature_replay", "request.plugin_call_replay", 401)]
    [Arguments("too-large", "request.signature_too_large", "request.plugin_call_too_large", 413)]
    [Arguments("bad-signature", "request.signature_invalid", "request.plugin_call_invalid", 401)]
    [Arguments("replay", "request.signature_replay", "request.plugin_call_replay", 401)]
    public async Task PayloadMatrix_BothProtocols_SharedCases(string scenario, string requestCode, string pluginCode, int statusCode)
    {
        var request = await RunRequestAsync(scenario);

        await Assert.That(request.Invoked).IsFalse();
        await Assert.That(request.Status).IsEqualTo(statusCode);
        await Assert.That(request.Code).IsEqualTo(requestCode);

        var plugin = await RunPluginAsync(scenario);

        await Assert.That(plugin.Invoked).IsFalse();
        await Assert.That(plugin.Status).IsEqualTo(statusCode);
        await Assert.That(plugin.Code).IsEqualTo(pluginCode);
    }

    /// <summary>
    /// 验证两套协议的合法请求都放行
    /// </summary>
    [Test]
    public async Task ValidSignature_BothProtocols_Pass()
    {
        var request = await RunRequestAsync("valid");
        await Assert.That(request.Invoked).IsTrue();
        await Assert.That(request.Status).IsEqualTo(200);

        var plugin = await RunPluginAsync("valid");
        await Assert.That(plugin.Invoked).IsTrue();
        await Assert.That(plugin.Status).IsEqualTo(200);
    }

    /// <summary>
    /// 验证两套协议的载荷每个字段都参与签名
    /// </summary>
    /// <remarks>
    /// 抽公共机械时若漏掉某个字段，对应协议会出现「少一个字段仍通过」。
    /// 每个字段位改动一个字符后签名必须失效，两套协议各自覆盖全部字段。
    /// </remarks>
    /// <param name="fieldIndex">载荷字段序号</param>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    public async Task PayloadMatrix_EachFieldParticipates(int fieldIndex)
    {
        var request = await RunRequestAsync("valid", fieldIndex);
        await Assert.That(request.Invoked).IsFalse();
        await Assert.That(request.Code).IsEqualTo("request.signature_invalid");

        var plugin = await RunPluginAsync("valid", fieldIndex);
        await Assert.That(plugin.Invoked).IsFalse();
        await Assert.That(plugin.Code).IsEqualTo("request.plugin_call_invalid");
    }

    /// <summary>
    /// 验证请求签名被拒时记录安全审计指标
    /// </summary>
    /// <remarks>
    /// 插件互调侧早已记录安全拒绝审计，请求签名侧不得缺这一条。
    /// </remarks>
    [Test]
    public async Task RequestSignature_Denial_RecordsSecurityAudit()
    {
        var reasons = new List<string>();
        using var listener = TestHelpers.AttachCounterListener("furion.security.denied", [], reasons);

        var request = await RunRequestAsync("bad-signature");

        await Assert.That(request.Invoked).IsFalse();
        await Assert.That(reasons.ToArray()).Contains("signature_invalid");
    }

    /// <summary>
    /// 执行一次请求签名验签
    /// </summary>
    /// <param name="scenario">场景</param>
    /// <param name="mutatedField">签名时故意改动的载荷字段序号，空表示不改动</param>
    /// <returns>是否放行、状态码与错误码</returns>
    private static async Task<(bool Invoked, int Status, string? Code)> RunRequestAsync(string scenario, int? mutatedField = null)
    {
        var clock = new MutableTimeProvider { UtcNow = DateTimeOffset.FromUnixTimeSeconds(NowSeconds) };
        var context = new DefaultHttpContext { RequestServices = FurionTestAuthentication.CreateServices() };
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new FurionRequestSignatureMetadata()), "integrity"));
        var nonce = scenario == "malformed-nonce" ? "1234567" : "nonce-12345678";
        var timestamp = clock.UtcNow.ToUnixTimeSeconds() + (scenario == "out-of-window" ? -301 : 0);
        const string body = "signed body";
        var nonces = new FurionRequestNonceStore(clock);

        switch (scenario)
        {
            case "missing":
                SetRequestHeaders(context, timestamp, nonce);
                break;
            case "truncated-signature":
                SetRequestHeaders(context, timestamp, nonce);
                context.Request.Headers[FurionDefaults.RequestSignatureHeader] = FurionDefaults.RequestSignaturePrefix + "ab";
                break;
            case "too-large":
                await SignRequestAsync(context, "token", body, timestamp, nonce);
                context.Request.ContentLength = FurionDefaults.MaxSignedBodyBytes + 1;
                context.Request.Body = new MemoryStream(new byte[FurionDefaults.MaxSignedBodyBytes + 1]);
                break;
            case "bad-signature":
                await SignRequestAsync(context, "token", body, timestamp, nonce);
                context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("forged"));
                break;
            default:
                await SignRequestAsync(context, "token", body, timestamp, nonce, mutatedField);
                break;
        }

        var first = await InvokeRequestAsync(context, clock, nonces);
        if (scenario == "replay")
        {
            var replay = new DefaultHttpContext { RequestServices = FurionTestAuthentication.CreateServices() };
            replay.Response.Body = new MemoryStream();
            replay.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new FurionRequestSignatureMetadata()), "integrity"));
            await SignRequestAsync(replay, "token", body, timestamp, nonce);
            return await InvokeRequestAsync(replay, clock, nonces, expectInvoked: false);
        }

        return first;
    }

    /// <summary>
    /// 执行请求签名中间件并读取结论
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="clock">时钟</param>
    /// <param name="nonces">随机串记录</param>
    /// <param name="expectInvoked">是否期望放行</param>
    /// <returns>是否放行、状态码与错误码</returns>
    private static async Task<(bool Invoked, int Status, string? Code)> InvokeRequestAsync(DefaultHttpContext context,
        TimeProvider clock, FurionRequestNonceStore nonces, bool expectInvoked = true)
    {
        var invoked = false;
        var middleware = new FurionRequestSignatureMiddleware(_ =>
        {
            invoked = true;
            return Task.CompletedTask;
        }, clock);
        await middleware.InvokeAsync(context, new FurionOptions(), nonces);
        _ = expectInvoked;
        return (invoked, context.Response.StatusCode, invoked ? null : await ReadCodeAsync(context));
    }

    /// <summary>
    /// 执行一次插件互调验签
    /// </summary>
    /// <param name="scenario">场景</param>
    /// <param name="mutatedField">签名时故意改动的载荷字段序号，空表示不改动</param>
    /// <returns>是否放行、状态码与错误码</returns>
    private static async Task<(bool Invoked, int Status, string? Code)> RunPluginAsync(string scenario, int? mutatedField = null)
    {
        var clock = new MutableTimeProvider { UtcNow = DateTimeOffset.FromUnixTimeSeconds(NowSeconds) };
        var key = new FurionPluginCallKey();
        var context = CreatePluginContext();
        var nonce = scenario == "malformed-nonce" ? new string('a', 31) : new string('a', 32);
        var timestamp = clock.UtcNow.ToUnixTimeSeconds() + (scenario == "out-of-window" ? -301 : 0);
        const string body = "interop body";
        var nonces = new FurionRequestNonceStore(clock);

        switch (scenario)
        {
            case "missing":
                SetPluginHeaders(context, timestamp, nonce, signature: null);
                break;
            case "truncated-signature":
                await SignPluginAsync(context, key, timestamp, nonce, body);
                context.Request.Headers[FurionDefaults.PluginCallSignatureHeader] = FurionDefaults.PluginCallSignaturePrefix + "ab";
                break;
            case "too-large":
                await SignPluginAsync(context, key, timestamp, nonce, body);
                context.Request.ContentLength = FurionDefaults.MaxSignedBodyBytes + 1;
                context.Request.Body = new MemoryStream(new byte[FurionDefaults.MaxSignedBodyBytes + 1]);
                break;
            case "bad-signature":
                await SignPluginAsync(context, key, timestamp, nonce, body);
                context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("forged"));
                break;
            default:
                await SignPluginAsync(context, key, timestamp, nonce, body, mutatedField);
                break;
        }

        var first = await InvokePluginAsync(context, key, clock, nonces);
        if (scenario == "replay")
        {
            var replay = CreatePluginContext();
            await SignPluginAsync(replay, key, timestamp, nonce, body);
            return await InvokePluginAsync(replay, key, clock, nonces);
        }

        return first;
    }

    /// <summary>
    /// 执行插件互调验证中间件并读取结论
    /// </summary>
    /// <param name="context">请求上下文</param>
    /// <param name="key">互调密钥</param>
    /// <param name="clock">时钟</param>
    /// <param name="nonces">随机串记录</param>
    /// <returns>是否放行、状态码与错误码</returns>
    private static async Task<(bool Invoked, int Status, string? Code)> InvokePluginAsync(DefaultHttpContext context,
        FurionPluginCallKey key, TimeProvider clock, FurionRequestNonceStore nonces)
    {
        var invoked = false;
        var middleware = new FurionPluginCallSignatureMiddleware(_ =>
        {
            invoked = true;
            return Task.CompletedTask;
        }, clock);
        await middleware.InvokeAsync(context, key, nonces, new FurionPluginCallDepth(), new FurionOptions());
        return (invoked, context.Response.StatusCode, invoked ? null : await ReadCodeAsync(context));
    }

    /// <summary>
    /// 构建插件互调请求上下文
    /// </summary>
    /// <returns>请求上下文</returns>
    private static DefaultHttpContext CreatePluginContext()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/furion/demo/orders";
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>
    /// 写入请求签名头并保持 Authorization
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="timestamp">时间戳</param>
    /// <param name="nonce">随机串</param>
    private static void SetRequestHeaders(DefaultHttpContext context, long timestamp, string nonce)
    {
        context.Request.Headers.Authorization = "Bearer token";
        context.Request.Headers[FurionDefaults.RequestSignatureTimestampHeader] = timestamp.ToString(CultureInfo.InvariantCulture);
        context.Request.Headers[FurionDefaults.RequestSignatureNonceHeader] = nonce;
    }

    /// <summary>
    /// 按规范化载荷为请求签名
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="token">签名令牌</param>
    /// <param name="body">请求体</param>
    /// <param name="timestamp">时间戳</param>
    /// <param name="nonce">随机串</param>
    /// <param name="mutatedField">签名时故意改动的载荷字段序号，空表示不改动</param>
    /// <returns>完成签名的任务</returns>
    private static Task SignRequestAsync(DefaultHttpContext context, string token, string body, long timestamp,
        string nonce, int? mutatedField = null)
    {
        SetRequestHeaders(context, timestamp, nonce);
        var path = context.Request.PathBase.ToUriComponent() + context.Request.Path.ToUriComponent() + context.Request.QueryString.Value;
        var bodyHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        var tenant = context.Request.Headers.TryGetValue(FurionDefaults.TenantHeaderName, out var tenantValues) ? tenantValues.ToString() : string.Empty;
        var payload = timestamp.ToString(CultureInfo.InvariantCulture) + "\n" + nonce + "\n" + context.Request.Method + "\n" + context.Request.Host.Value + "\n" + tenant + "\n" + (context.Request.ContentType ?? string.Empty) + "\n" + path + "\n" + bodyHash;
        if (mutatedField is { } field)
        {
            payload = MutatePayloadField(payload, field);
        }

        context.Request.Headers[FurionDefaults.RequestSignatureHeader] =
            FurionDefaults.RequestSignaturePrefix + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(payload)));
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 写入互调头
    /// </summary>
    /// <param name="context">请求上下文</param>
    /// <param name="timestamp">时间戳</param>
    /// <param name="nonce">随机串</param>
    /// <param name="signature">签名头取值，空表示省略签名头</param>
    private static void SetPluginHeaders(DefaultHttpContext context, long timestamp, string nonce, string? signature)
    {
        context.Request.Headers[FurionDefaults.PluginCallCallerHeader] = "alpha";
        context.Request.Headers[FurionDefaults.PluginCallDepthHeader] = "1";
        context.Request.Headers[FurionDefaults.PluginCallTimestampHeader] = timestamp.ToString(CultureInfo.InvariantCulture);
        context.Request.Headers[FurionDefaults.PluginCallNonceHeader] = nonce;
        if (signature is not null)
        {
            context.Request.Headers[FurionDefaults.PluginCallSignatureHeader] = signature;
        }
    }

    /// <summary>
    /// 按规范化载荷为插件互调请求签名
    /// </summary>
    /// <param name="context">请求上下文</param>
    /// <param name="key">互调密钥</param>
    /// <param name="timestamp">时间戳</param>
    /// <param name="nonce">随机串</param>
    /// <param name="body">请求体</param>
    /// <param name="mutatedField">签名时故意改动的载荷字段序号，空表示不改动</param>
    /// <returns>完成签名的任务</returns>
    private static async Task SignPluginAsync(DefaultHttpContext context, FurionPluginCallKey key, long timestamp,
        string nonce, string body, int? mutatedField = null)
    {
        var bodyHash = body.Length == 0
            ? FurionPluginCallProtocol.EmptyBodySha256
            : await FurionPluginCallProtocol.ComputeBodySha256Async(new StringContent(body, Encoding.UTF8), FurionDefaults.MaxSignedBodyBytes, CancellationToken.None);
        var path = context.Request.PathBase.ToUriComponent() + context.Request.Path.ToUriComponent() + context.Request.QueryString.Value;
        var payload = FurionPluginCallProtocol.BuildPayload("alpha", string.Empty, "1",
            timestamp.ToString(CultureInfo.InvariantCulture), nonce, context.Request.Method, path, bodyHash);
        if (mutatedField is { } field)
        {
            payload = MutatePayloadField(payload, field);
        }

        SetPluginHeaders(context, timestamp, nonce, key.Sign("alpha", payload));
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
    }

    /// <summary>
    /// 把规范化载荷的指定字段末尾追加一个字符
    /// </summary>
    /// <param name="payload">规范化载荷</param>
    /// <param name="fieldIndex">字段序号</param>
    /// <returns>改动后的载荷</returns>
    private static string MutatePayloadField(string payload, int fieldIndex)
    {
        var fields = payload.Split('\n');
        fields[fieldIndex] += "X";
        return string.Join('\n', fields);
    }

    /// <summary>
    /// 读取响应稳定错误码
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>稳定错误码</returns>
    private static async Task<string?> ReadCodeAsync(DefaultHttpContext context)
    {
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>
    /// 可推进当前时间的时钟
    /// </summary>
    private sealed class MutableTimeProvider : TimeProvider
    {
        /// <summary>
        /// 当前时间
        /// </summary>
        public DateTimeOffset UtcNow { get; set; }

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
