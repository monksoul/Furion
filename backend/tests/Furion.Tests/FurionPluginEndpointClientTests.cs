// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 插件端点调用客户端的单元测试
/// </summary>
/// <remarks>
/// 覆盖请求签名、租户头、调用链深度、命名客户端路由、请求体上限与响应体上限。
/// 参数为空、自调用、目标标识非法、路径越界与超限都要求被拒绝。
/// </remarks>
public sealed class FurionPluginEndpointClientTests
{
    /// <summary>
    /// 验证互调默认基地址使用本机回环别名
    /// </summary>
    [Test]
    public async Task DefaultEndpointClientBaseUrl_UsesLoopbackAlias()
    {
        await Assert.That(FurionDefaults.DefaultEndpointClientBaseUrl).IsEqualTo("http://" + FurionLoopbackAddress.LocalHost);
        await Assert.That(FurionLoopbackAddress.IsLoopbackHost(FurionLoopbackAddress.LocalHost)).IsTrue();
        await Assert.That(FurionLoopbackAddress.IsLoopbackHost(FurionLoopbackAddress.Host)).IsTrue();
    }

    /// <summary>
    /// 验证空参数被拒绝
    /// </summary>
    [Test]
    public async Task Constructor_NullArgs_Throw()
    {
        var key = new FurionPluginCallKey();
        var depth = new FurionPluginCallDepth();
        using var http = new HttpClient();

        var exception = (await Assert.That(() => new FurionPluginEndpointClient(static id => "furion/" + id, " ", "http://localhost", http, key, depth)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("callerPluginId");
        var exceptionNullCaller = (await Assert.That(() => new FurionPluginEndpointClient(static id => "furion/" + id, null!, "http://localhost", http, key, depth)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exceptionNullCaller.ParamName).IsEqualTo("callerPluginId");
        var exception2 = (await Assert.That(() => new FurionPluginEndpointClient(static id => "furion/" + id, "caller", " ", http, key, depth)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("baseUrl");
        var exception4 = (await Assert.That(() => new FurionPluginEndpointClient(static id => "furion/" + id, "caller", "http://localhost", null!, key, depth)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("client");
        var exception6 = (await Assert.That(() => new FurionPluginEndpointClient(static id => "furion/" + id, "caller", "http://localhost", http, null!, depth)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception6.ParamName).IsEqualTo("key");
        var exception9 = (await Assert.That(() => new FurionPluginEndpointClient(static id => "furion/" + id, "caller", "http://localhost", http, key, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception9.ParamName).IsEqualTo("depth");
    }

    /// <summary>
    /// 验证命名客户端处理器复用且缓存有上限
    /// </summary>
    /// <remarks>
    /// 同一目标插件反复取客户端只缓存一个处理器。
    /// 缓存处理器数不超过上限。
    /// </remarks>
    [Test]
    public async Task GetClient_ReusesHandler_AndCapsTheCache()
    {
        var key = new FurionPluginCallKey();
        var depth = new FurionPluginCallDepth();
        using var http = new HttpClient();
        var client = new FurionPluginEndpointClient(static id => "furion/" + id, "caller", "http://localhost", http, key, depth);

        using var first = client.GetClient("demo");
        using var second = client.GetClient("demo");
        await Assert.That(client.CachedHandlerCount).IsEqualTo(1);

        var total = FurionPluginEndpointClient.MaxCachedHandlers + 24;
        for (var index = 0; index < total; index++)
        {
            using var clientForTarget = client.GetClient("plugin-" + index.ToString(CultureInfo.InvariantCulture));
        }

        await Assert.That(client.CachedHandlerCount <= FurionPluginEndpointClient.MaxCachedHandlers).IsTrue().Because($"The handler cache grew to {client.CachedHandlerCount} entries.");
    }

    /// <summary>
    /// 验证每个请求附带调用方身份与互调签名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_StampsInteropSignatureOverCanonicalPayload(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler, out var key);

        await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "users/1"), HttpCompletionOption.ResponseContentRead, cancellationToken);

        var request = handler.LastRequest!;
        var nonce = request.Headers.GetValues(FurionDefaults.PluginCallNonceHeader).Single();
        await Assert.That(request.Headers.GetValues(FurionDefaults.PluginCallCallerHeader).Single()).IsEqualTo("caller");
        await Assert.That(request.Headers.GetValues(FurionDefaults.PluginCallTimestampHeader).Single()).IsEqualTo("1700000000");
        await Assert.That(nonce).Length().IsEqualTo(32);
        await Assert.That(request.Headers.Contains(FurionDefaults.TenantHeaderName)).IsFalse();
        var payload = FurionPluginCallProtocol.BuildPayload("caller", string.Empty, "1", "1700000000", nonce, "GET", "/furion/demo/users/1", FurionPluginCallProtocol.EmptyBodySha256);

        await Assert.That(request.Headers.GetValues(FurionDefaults.PluginCallSignatureHeader).Single()).IsEqualTo(key.Sign("caller", payload));
    }

    /// <summary>
    /// 验证租户存在时携带租户头并纳入签名载荷
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_TenantPresent_SignsTenantSegment(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var tenant = new FurionTenant();
        var client = CreateClient(handler, out var key, tenant);
        using var scope = tenant.Change(new FurionTenantIdentity("acme"));

        await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "users/1"), HttpCompletionOption.ResponseContentRead, cancellationToken);

        var request = handler.LastRequest!;
        var nonce = request.Headers.GetValues(FurionDefaults.PluginCallNonceHeader).Single();
        await Assert.That(request.Headers.GetValues(FurionDefaults.TenantHeaderName).Single()).IsEqualTo("acme");
        var payload = FurionPluginCallProtocol.BuildPayload("caller", "acme", "1", "1700000000", nonce, "GET", "/furion/demo/users/1", FurionPluginCallProtocol.EmptyBodySha256);

        await Assert.That(request.Headers.GetValues(FurionDefaults.PluginCallSignatureHeader).Single()).IsEqualTo(key.Sign("caller", payload));
    }

    /// <summary>
    /// 验证有请求体时摘要取请求体 SHA-256
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_WithBody_SignsBodyDigest(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler, out var key);

        await client.PostAsync<DemoData>("demo", "users", new { name = "furion" }, cancellationToken);

        var request = handler.LastRequest!;
        var nonce = request.Headers.GetValues(FurionDefaults.PluginCallNonceHeader).Single();
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("{\"name\":\"furion\"}")));
        await Assert.That(digest).IsNotEqualTo(FurionPluginCallProtocol.EmptyBodySha256);
        var payload = FurionPluginCallProtocol.BuildPayload("caller", string.Empty, "1", "1700000000", nonce, "POST", "/furion/demo/users", digest);

        await Assert.That(request.Headers.GetValues(FurionDefaults.PluginCallSignatureHeader).Single()).IsEqualTo(key.Sign("caller", payload));
    }

    /// <summary>
    /// 验证空请求体摘要固定为空串 SHA-256
    /// </summary>
    [Test]
    public async Task EmptyBodyDigest_IsSha256OfEmptyString()
    {
        await Assert.That(FurionPluginCallProtocol.EmptyBodySha256).IsEqualTo("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData([]))).IsEqualTo(FurionPluginCallProtocol.EmptyBodySha256);
    }

    /// <summary>
    /// 验证调用链深度按当前上下文加一
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_DepthIncrementsFromCurrentContext(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var depth = new FurionPluginCallDepth();
        using var http = new HttpClient();
        var client = new FurionPluginEndpointClient(static id => "furion/" + id, "caller", "http://localhost", new HttpClient(handler), new FurionPluginCallKey(), depth, tenant: null, new FixedTimeProvider());

        await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "users/1"), HttpCompletionOption.ResponseContentRead, cancellationToken);
        await Assert.That(handler.LastRequest!.Headers.GetValues(FurionDefaults.PluginCallDepthHeader).Single()).IsEqualTo("1");
        using (depth.Enter(4))
        {
            await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "users/2"), HttpCompletionOption.ResponseContentRead, cancellationToken);
        }

        await Assert.That(handler.LastRequest!.Headers.GetValues(FurionDefaults.PluginCallDepthHeader).Single()).IsEqualTo("5");
    }

    /// <summary>
    /// 验证自调在发出请求之前被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_SelfCall_Throws(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);

        var exception = (await Assert.That(async () => await client.GetAsync<DemoData>("caller", "users/1", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.self_call");
        await Assert.That(handler.Requests).IsEmpty();
    }

    /// <summary>
    /// 验证命名客户端拼接路由并拒绝路径越界
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetClient_BuildsRouteUri_AndRejectsPathEscapes(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);

        using (var named = client.GetClient("demo"))
        {
            using var users = new HttpRequestMessage(HttpMethod.Get, "users/1");
            using var usersResponse = await named.SendAsync(users, cancellationToken);
            await Assert.That(handler.LastRequest!.RequestUri!.ToString()).IsEqualTo("http://localhost:5000/furion/demo/users/1");

            using var escape = new HttpRequestMessage(HttpMethod.Get, "/roles");
            await Assert.That(async () => await named.SendAsync(escape, cancellationToken)).ThrowsExactly<ArgumentException>();
        }

        using var other = client.GetClient("other");
        using var otherRequest = new HttpRequestMessage(HttpMethod.Get, "users/1");
        using var otherResponse = await other.SendAsync(otherRequest, cancellationToken);
        await Assert.That(handler.LastRequest!.RequestUri!.ToString()).IsEqualTo("http://localhost:5000/furion/other/users/1");
    }

    /// <summary>
    /// 验证非法目标插件标识被拒绝
    /// </summary>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("Demo")]
    [Arguments("de mo")]
    [Arguments("demo/other")]
    [Arguments("demo:8080")]
    [Arguments("..")]
    [Arguments("demo/../other")]
    [Arguments("-demo")]
    public async Task SendAsync_InvalidTargetPluginId_Throws(string targetPluginId, CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);

        var exception = (await Assert.That(async () => await client.GetAsync<DemoData>(targetPluginId, "users/1", cancellationToken)).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("targetPluginId");
        await Assert.That(handler.Requests).IsEmpty();
    }

    /// <summary>
    /// 验证转发时复制原请求并保留方法与请求头
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_ForwardsOriginalRequest(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Put, "items/1");
        request.Headers.Add("X-Custom", "furion");

        await client.SendAsync("demo", request, HttpCompletionOption.ResponseContentRead, cancellationToken);

        await Assert.That(handler.LastRequest).IsNotSameReferenceAs(request);
        await Assert.That(request.Method).IsEqualTo(HttpMethod.Put);
        await Assert.That(handler.LastRequest!.Headers.GetValues("X-Custom").Single()).IsEqualTo("furion");
    }

    /// <summary>
    /// 验证空请求被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_NullRequest_Throws(CancellationToken cancellationToken)
    {
        var client = CreateClient(new CapturingHandler());

        var exception = (await Assert.That(async () => await client.SendAsync("demo", null!, HttpCompletionOption.ResponseContentRead, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("request");
    }

    /// <summary>
    /// 验证 GET 直接反序列化成功响应体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetAsync_ParsesFurionResult(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);

        var result = await client.GetAsync<DemoData>("demo", "users/1", cancellationToken);

        await Assert.That(result.Name).IsEqualTo("furion");
        await Assert.That(handler.LastMethod).IsEqualTo(HttpMethod.Get);
    }

    /// <summary>
    /// 验证空路径被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetAsync_BlankPath_Throws(CancellationToken cancellationToken)
    {
        var client = CreateClient(new CapturingHandler());

        var exception = (await Assert.That(async () => await client.GetAsync<DemoData>("demo", " ", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("requestUri");
        var exception2 = (await Assert.That(async () => await client.PostAsync<DemoData>("demo", "", cancellationToken: cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("requestUri");
    }

    /// <summary>
    /// 验证 POST 序列化 JSON 请求体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PostAsync_SerializesJsonBody(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);

        await client.PostAsync<DemoData>("demo", "users", new { name = "furion", level = 3 }, cancellationToken);

        await Assert.That(handler.LastMethod).IsEqualTo(HttpMethod.Post);
        await Assert.That(handler.LastContentType).IsEqualTo("application/json");
        await Assert.That(handler.LastBody).IsEqualTo("{\"name\":\"furion\",\"level\":3}");
    }

    /// <summary>
    /// 验证 PUT、DELETE 与 QUERY 方法
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PutDeleteQuery_UseCorrectMethods(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);

        await client.PutAsync<DemoData>("demo", "users/1", new { name = "x" }, cancellationToken);
        await Assert.That(handler.LastMethod).IsEqualTo(HttpMethod.Put);
        await client.DeleteAsync<DemoData>("demo", "users/1", cancellationToken);
        await Assert.That(handler.LastMethod).IsEqualTo(HttpMethod.Delete);
        await Assert.That(handler.LastHasContent).IsFalse();
        await client.QueryAsync<DemoData>("demo", "users/search", new { keyword = "x" }, cancellationToken);
        await Assert.That(handler.LastMethod!.Method).IsEqualTo("QUERY");
        await Assert.That(handler.LastHasContent).IsTrue();
    }

    /// <summary>
    /// 验证目标插件返回非成功状态码时抛远端失败异常并携带状态码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CallAsync_NonSuccessStatus_ThrowsRemoteFailure(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler { Respond = () => new HttpResponseMessage(HttpStatusCode.NotFound) { ReasonPhrase = "Not Found", Content = new StringContent("null", Encoding.UTF8, "application/json") } };
        var client = CreateClient(handler);

        var exception = (await Assert.That(async () => await client.GetAsync<DemoData>("demo", "users/1", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.remote_failed");
        await Assert.That(exception.HttpStatusCode).IsEqualTo(404);
        await Assert.That(exception.TargetPluginId).IsEqualTo("demo");
        await Assert.That(exception.Message).Contains("Not Found");
    }

    /// <summary>
    /// 验证缓冲模式下发送遇非 2xx 转成调用异常
    /// </summary>
    /// <remarks>
    /// 缓冲模式下响应体已读入内存，非 2xx 必须抛调用异常。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_NonSuccess_ContentRead_ThrowsRemoteFailure(CancellationToken cancellationToken)
    {
        var disposed = 0;
        var handler = new CapturingHandler
        {
            Respond = () => new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                ReasonPhrase = "Not Found",
                Content = new CountingContent("{\"title\":\"missing\"}", () => Interlocked.Increment(ref disposed))
            }
        };
        var client = CreateClient(handler);

        var exception = (await Assert.That(async () => await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "users/1"), HttpCompletionOption.ResponseContentRead, cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.remote_failed");
        await Assert.That(exception.HttpStatusCode).IsEqualTo(404);
        await Assert.That(exception.TargetPluginId).IsEqualTo("demo");
        await Assert.That(Volatile.Read(ref disposed)).IsEqualTo(1).Because("A non-2xx response must be disposed when SendAsync throws.");
    }

    /// <summary>
    /// 验证命名客户端按响应头就绪模式也把非 2xx 转成调用异常
    /// </summary>
    /// <remarks>
    /// 非 2xx 不因响应体未读而原样交给调用方。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetClient_NonSuccess_ThrowsRemoteFailureRegardlessOfBuffering(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler
        {
            Respond = () => new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                ReasonPhrase = "Not Found",
                Content = new StringContent("null", Encoding.UTF8, "application/json")
            }
        };
        var client = CreateClient(handler);
        using var named = client.GetClient("demo");
        using var request = new HttpRequestMessage(HttpMethod.Get, "users/1");

        var exception = (await Assert.That(async () => await named.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin_call.remote_failed");
    }

    /// <summary>
    /// 验证调用选项的地址、超时与重试校验
    /// </summary>
    [Test]
    public async Task Options_BaseUrlValidation()
    {
        new FurionOptions().Validate();
        new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientBaseUrl = "https://example.com"
            }
        }.Validate();

        var exception = (await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientBaseUrl = "not a uri"
            }
        }.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("EndpointClientBaseUrl");
        var exception2 = (await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientBaseUrl = "ftp://example.com"
            }
        }.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("EndpointClientBaseUrl");
        var exception3 = (await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientTimeout = TimeSpan.Zero
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("EndpointClientTimeout");
        var exception4 = (await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientRetryCount = -1
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("EndpointClientRetryCount");
        var exception5 = (await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientRetryDelay = TimeSpan.FromMilliseconds(-1)
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("EndpointClientRetryDelay");
    }

    /// <summary>
    /// 验证表单编码请求体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_FormUrlEncoded_SendsForm(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Post, "login") { Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = "furion", ["level"] = "3" }) };

        await client.SendAsync("demo", request, HttpCompletionOption.ResponseContentRead, cancellationToken);

        await Assert.That(handler.LastContentType).IsEqualTo("application/x-www-form-urlencoded");
        await Assert.That(handler.LastBody).IsEqualTo("name=furion&level=3");
    }

    /// <summary>
    /// 验证多部分表单保留各部分
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_MultipartFormData_PreservesParts(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent("furion", Encoding.UTF8, "text/plain"), "name");
        content.Add(new ByteArrayContent([1, 2, 3]), "blob", "data.bin");
        using var request = new HttpRequestMessage(HttpMethod.Post, "upload") { Content = content };

        await client.SendAsync("demo", request, HttpCompletionOption.ResponseContentRead, cancellationToken);

        await Assert.That(handler.LastContentType).StartsWith("multipart/form-data");
        await Assert.That(handler.LastBody).Contains("name=name");
        await Assert.That(handler.LastBody).Contains("data.bin");
    }

    /// <summary>
    /// 验证二进制、文本与流响应读取
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_BinaryTextAndStreamResponses_ReadCorrectly(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);

        handler.Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([9, 8, 7]) };
        using (var binary = await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "file"), HttpCompletionOption.ResponseContentRead, cancellationToken))
        {
            await Assert.That(await binary.Content.ReadAsByteArrayAsync(cancellationToken)).IsEquivalentTo(new byte[] { 9, 8, 7 }, CollectionOrdering.Matching);
        }

        handler.Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("plain text", Encoding.UTF8, "text/plain") };
        using (var text = await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "page"), HttpCompletionOption.ResponseContentRead, cancellationToken))
        {
            await Assert.That(await text.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("plain text");
        }

        handler.Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream("streamed"u8.ToArray())) };
        using (var stream = await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "stream"), HttpCompletionOption.ResponseContentRead, cancellationToken))
        {
            await Assert.That(await stream.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("streamed");
        }
    }

    /// <summary>
    /// 验证事件流帧可按 SSE 语义读取
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_EventStream_FramesCanBeRead(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);
        handler.Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data: hello\n\ndata: world\n\n", Encoding.UTF8, "text/event-stream") };

        using var response = await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "events"), HttpCompletionOption.ResponseContentRead, cancellationToken);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var events = payload.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(segment => segment.Replace("data: ", "", StringComparison.Ordinal));

        await Assert.That(events).IsEquivalentTo(["hello", "world"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证按响应头就绪返回时不缓冲响应体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_ResponseHeadersRead_CompletesWithoutBuffering(CancellationToken cancellationToken)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = CreateClient(new BlockingContentHandler(gate));
        using var named = client.GetClient("demo");
        using var request = new HttpRequestMessage(HttpMethod.Get, "stream");

        using var response = await named.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        gate.TrySetResult();
        using var second = new HttpRequestMessage(HttpMethod.Get, "stream");
        using var secondResponse = await named.SendAsync(second, HttpCompletionOption.ResponseHeadersRead, cancellationToken).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(secondResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    /// <summary>
    /// 验证基地址解析在服务器为空时回退配置值
    /// </summary>
    [Test]
    public async Task ResolvePluginHttpClientBaseUrl_NullServer_FallsBackToConfigured()
    {
        await Assert.That(FurionPluginEndpointClientFactory.ResolveBaseUrl(null, "http://localhost")).IsEqualTo("http://localhost");
    }

    /// <summary>
    /// 验证无地址特征或空地址时回退配置值
    /// </summary>
    [Test]
    public async Task ResolvePluginHttpClientBaseUrl_NoAddresses_FallsBackToConfigured()
    {
        var bare = new FakeServer(new FeatureCollection());
        var empty = new FakeServer(new FeatureCollection());
        empty.Features.Set<IServerAddressesFeature>(new ServerAddressesFeature());

        await Assert.That(FurionPluginEndpointClientFactory.ResolveBaseUrl(bare, "http://localhost")).IsEqualTo("http://localhost");
        await Assert.That(FurionPluginEndpointClientFactory.ResolveBaseUrl(empty, "http://localhost")).IsEqualTo("http://localhost");
    }

    /// <summary>
    /// 验证请求体超过上限按冻结错误码拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CallAsync_BodyOverLimit_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler, out _, maxBodyBytes: 16);

        var exception = (await Assert.That(async () => await client.PostAsync<string>("demo", "echo", new { Payload = new string('x', 100) }, cancellationToken)).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception.Code).IsEqualTo("endpoint.body_too_large");
        await Assert.That(handler.LastRequest).IsNull();
    }

    /// <summary>
    /// 验证响应体超过上限按冻结错误码放弃
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CallAsync_ResponseOverLimit_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler { Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('y', 100), Encoding.UTF8, "application/json") } };
        var client = CreateClient(handler, out _, maxResponseBytes: 16);

        var exception = (await Assert.That(async () => await client.GetAsync<string>("demo", "big", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin_call.response_too_large");
    }

    /// <summary>
    /// 验证响应体无长度声明时按读取量计数封顶
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CallAsync_ResponseWithoutLength_OverLimit_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler { Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(100) } };
        var client = CreateClient(handler, out _, maxResponseBytes: 16);

        var exception = (await Assert.That(async () => await client.GetAsync<string>("demo", "big", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin_call.response_too_large");
    }

    /// <summary>
    /// 验证命名客户端对无长度响应超限时给冻结错误码
    /// </summary>
    /// <remarks>
    /// 内层缓冲上限小于响应体，超限必须给冻结错误码而不是通用网络异常。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetClient_ResponseWithoutLength_OverLimit_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler { Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(100) } };
        using var inner = new HttpClient(handler) { MaxResponseContentBufferSize = 16 };
        var client = new FurionPluginEndpointClient(static id => "furion/" + id, "caller", "http://localhost:5000/", inner, new FurionPluginCallKey(), new FurionPluginCallDepth(), tenant: null, new FixedTimeProvider(), maxResponseBytes: 16);
        using var named = client.GetClient("demo");

        var exception = (await Assert.That(async () => await named.GetAsync("big", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin_call.response_too_large");
    }

    /// <summary>
    /// 验证基地址解析取宿主真实监听地址
    /// </summary>
    [Test]
    public async Task ResolvePluginHttpClientBaseUrl_WithAddresses_PrefersServerAddress()
    {
        var server = new FakeServer(new FeatureCollection());
        var addresses = new ServerAddressesFeature();
        addresses.Addresses.Add("http://localhost:5120");
        server.Features.Set<IServerAddressesFeature>(addresses);

        await Assert.That(FurionPluginEndpointClientFactory.ResolveBaseUrl(server, "http://localhost")).IsEqualTo("http://localhost:5120");
    }

    /// <summary>
    /// 验证同一目标插件的命名客户端复用处理器
    /// </summary>
    [Test]
    public async Task GetClient_ReusesNamedHandler()
    {
        var client = CreateClient(new CapturingHandler());

        using var first = client.GetClient("demo");
        using var second = client.GetClient("demo");

        await Assert.That(client.CachedHandlerCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证命名客户端把地址基线设为目标插件前缀并沿用互调签名链路
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetClient_BaseAddressAndSignatureFollowTargetPrefix(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler, out var key);
        using var named = client.GetClient("demo");

        await Assert.That(named.BaseAddress!.ToString()).IsEqualTo("http://localhost:5000/furion/demo/");
        var data = await named.GetFromJsonAsync<DemoData>("users/1", cancellationToken);

        await Assert.That(data!.Name).IsEqualTo("furion");
        await Assert.That(handler.LastMethod).IsEqualTo(HttpMethod.Get);
        var request = handler.LastRequest!;
        await Assert.That(request.Headers.GetValues(FurionDefaults.PluginCallCallerHeader).Single()).IsEqualTo("caller");
        var nonce = request.Headers.GetValues(FurionDefaults.PluginCallNonceHeader).Single();
        var payload = FurionPluginCallProtocol.BuildPayload("caller", string.Empty, "1", "1700000000", nonce, "GET", "/furion/demo/users/1", FurionPluginCallProtocol.EmptyBodySha256);
        await Assert.That(request.Headers.GetValues(FurionDefaults.PluginCallSignatureHeader).Single()).IsEqualTo(key.Sign("caller", payload));
    }

    /// <summary>
    /// 验证命名客户端把非 2xx 转成调用异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetClient_NonSuccess_ThrowsCallException(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler
        {
            Respond = static () => new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("{\"detail\":\"denied\"}", Encoding.UTF8, "application/json")
            }
        };
        var client = CreateClient(handler);
        using var named = client.GetClient("demo");

        var exception = (await Assert.That(() => named.GetFromJsonAsync<DemoData>("users/1", cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;

        await Assert.That(exception.Message).Contains("denied");
    }

    /// <summary>
    /// 验证命名客户端拒绝越出目标前缀的路径
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetClient_PathEscapingPrefix_Throws(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler();
        var client = CreateClient(handler);
        using var named = client.GetClient("demo");

        await Assert.That(async () => await named.GetAsync("../../admin/secret", cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(handler.LastRequest).IsNull();
    }

    /// <summary>
    /// 验证命名客户端拒绝超过上限的响应体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetClient_OversizedResponse_Throws(CancellationToken cancellationToken)
    {
        var handler = new CapturingHandler
        {
            Respond = static () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new string('x', 2048), Encoding.UTF8, "application/json")
            }
        };
        var client = CreateClient(handler, out _, maxResponseBytes: 1024);
        using var named = client.GetClient("demo");

        await Assert.That(async () => await named.GetStringAsync("users/1", cancellationToken)).ThrowsExactly<FurionPluginCallException>();
    }

    /// <summary>
    /// 创建端点调用客户端
    /// </summary>
    /// <param name="handler">消息处理器</param>
    /// <returns>端点调用客户端</returns>
    private static FurionPluginEndpointClient CreateClient(HttpMessageHandler handler)
        => new(static id => "furion/" + id, "caller", "http://localhost:5000/", new HttpClient(handler), new FurionPluginCallKey(), new FurionPluginCallDepth(), tenant: null, new FixedTimeProvider());

    /// <summary>
    /// 创建端点调用客户端并暴露签名密钥
    /// </summary>
    /// <param name="handler">消息处理器</param>
    /// <param name="key">互调密钥</param>
    /// <param name="tenant">租户上下文，默认空</param>
    /// <param name="maxBodyBytes">请求体字节上限，默认 1 MB</param>
    /// <param name="maxResponseBytes">响应体字节上限，默认 1 MB</param>
    /// <returns>端点调用客户端</returns>
    private static FurionPluginEndpointClient CreateClient(HttpMessageHandler handler, out FurionPluginCallKey key, IFurionTenant? tenant = null, long maxBodyBytes = 1024 * 1024, long maxResponseBytes = 1024 * 1024)
    {
        key = new FurionPluginCallKey();
        return new FurionPluginEndpointClient(static id => "furion/" + id, "caller", "http://localhost:5000/", new HttpClient(handler), key, new FurionPluginCallDepth(), tenant, new FixedTimeProvider(), maxBodyBytes, maxResponseBytes);
    }

    /// <summary>
    /// 测试用固定时钟
    /// </summary>
    /// <remarks>
    /// 时钟恒返回 Unix 时刻 1700000000，测试据此断言签名里的时间头。
    /// </remarks>
    private sealed class FixedTimeProvider : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    }

    /// <summary>
    /// 测试用 ASP.NET Core 服务器替身
    /// </summary>
    /// <remarks>
    /// 启动与停止方法直接返回已完成的任务。
    /// 保存地址特征集合，供基地址解析测试读取监听地址。
    /// </remarks>
    private sealed class FakeServer : IServer
    {
        /// <summary>
        /// 初始化服务器替身
        /// </summary>
        /// <param name="features">特征集合</param>
        public FakeServer(IFeatureCollection features) => Features = features;

        /// <inheritdoc />
        public IFeatureCollection Features { get; }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <inheritdoc />
        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// 测试用演示数据载体
    /// </summary>
    /// <remarks>
    /// 只含一个名称属性，供响应反序列化断言。
    /// </remarks>
    /// <param name="Name">名称</param>
    private sealed record DemoData(string Name);

    /// <summary>
    /// 测试用消息处理器，响应体内容流永不结束
    /// </summary>
    /// <remarks>
    /// 返回 200 响应，内容由阻塞流供给，放行信号不释放就读不完。
    /// 响应头就绪即可返回，不必等内容体。
    /// </remarks>
    /// <param name="gate">内容放行信号</param>
    private sealed class BlockingContentHandler(TaskCompletionSource gate) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BlockingReadStream(gate)) });
    }

    /// <summary>
    /// 测试用流，异步读取挂在放行信号上
    /// </summary>
    /// <remarks>
    /// 异步读取等放行信号后才返回 0 字节，同步读取与定位写方法不实现。
    /// 与阻塞内容处理器配合，模拟响应体一直不结束。
    /// </remarks>
    /// <param name="gate">读取放行信号</param>
    private sealed class BlockingReadStream(TaskCompletionSource gate) : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => gate.Task.ContinueWith(static _ => 0, cancellationToken, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// 测试用响应内容，不声明内容长度
    /// </summary>
    /// <remarks>
    /// 长度探测返回假且长度为 0，写出指定字节数。
    /// 响应体无长度声明时按读取量计数封顶。
    /// </remarks>
    /// <param name="size">字节数</param>
    private sealed class UnknownLengthContent(int size) : HttpContent
    {
        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(new byte[size]).AsTask();

        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) => stream.WriteAsync(new byte[size], cancellationToken).AsTask();

        /// <inheritdoc />
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>
    /// 记录释放次数的测试响应内容
    /// </summary>
    /// <param name="json">响应体文本</param>
    /// <param name="onDispose">释放时执行的回调</param>
    private sealed class CountingContent(string json, Action onDispose) : StringContent(json, Encoding.UTF8, "application/json")
    {
        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                onDispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// 测试用消息处理器，记录发出去的请求
    /// </summary>
    /// <remarks>
    /// 替换真实传输，把请求、方法、内容类型与请求体文本存到公开属性。
    /// 响应由可替换的响应工厂提供。
    /// </remarks>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        /// <summary>
        /// 最近捕获的请求
        /// </summary>
        public HttpRequestMessage? LastRequest { get; private set; }

        /// <summary>
        /// 全部已捕获的请求
        /// </summary>
        public List<HttpRequestMessage> Requests { get; } = [];

        /// <summary>
        /// 最近捕获的请求体文本
        /// </summary>
        public string? LastBody { get; private set; }

        /// <summary>
        /// 最近捕获的请求方法
        /// </summary>
        public HttpMethod? LastMethod { get; private set; }

        /// <summary>
        /// 最近捕获的请求是否携带请求体
        /// </summary>
        public bool LastHasContent { get; private set; }

        /// <summary>
        /// 最近捕获的请求内容类型
        /// </summary>
        public string? LastContentType { get; private set; }

        /// <summary>
        /// 响应工厂
        /// </summary>
        public Func<HttpResponseMessage> Respond { get; set; } = static () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"name\":\"furion\"}", Encoding.UTF8, "application/json") };

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            Requests.Add(request);
            LastMethod = request.Method;
            LastHasContent = request.Content is not null;
            LastContentType = request.Content?.Headers.ContentType?.MediaType;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return Respond();
        }
    }
}
