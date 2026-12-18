// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 互调重试处理器换发签名的测试
/// </summary>
/// <remarks>
/// 重试处理器只为原签名成立的请求换发新签名。
/// 原签名不成立时请求只发送一次。
/// </remarks>
public sealed class FurionPluginCallRetrySignatureTests
{
    /// <summary>
    /// 验证调用方标识与签名不符的请求不会被换发签名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ForgedCallerSignature_IsNotReissued(CancellationToken cancellationToken)
    {
        var capturing = new CapturingHandler();
        using var handler = CreateHandler(capturing, new FurionPluginCallKey());
        using var client = new HttpClient(handler);

        var forged = FurionDefaults.PluginCallSignaturePrefix + new string('a', 64);
        using var request = CreateRequest("trusted-plugin", forged);

        using var response = await client.SendAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.InternalServerError)
            .Because("the first transient response must be returned as is when the request is not reissued.");
        await Assert.That(capturing.Calls).IsEqualTo(1)
            .Because("a forged signature must not be reissued and the request must not be retried.");
        await Assert.That(capturing.Signatures).Contains(forged)
            .Because("the forged signature must reach the transport unchanged.");
    }

    /// <summary>
    /// 验证原签名成立的请求仍会换发新签名并重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task VerifiedSignature_IsReissuedAndRetried(CancellationToken cancellationToken)
    {
        var key = new FurionPluginCallKey();
        var capturing = new CapturingHandler();
        using var handler = CreateHandler(capturing, key);
        using var client = new HttpClient(handler);

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var nonce = new string('b', 64);
        var payload = FurionPluginCallProtocol.BuildPayload("trusted-plugin", string.Empty, "1", timestamp, nonce,
            "GET", "/furion/demo/api", FurionPluginCallProtocol.EmptyBodySha256);
        var signature = key.Sign("trusted-plugin", payload);

        using var request = CreateRequest("trusted-plugin", signature, timestamp, nonce);
        using var response = await client.SendAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(capturing.Calls).IsEqualTo(2)
            .Because("a request whose original signature verifies must still be retried.");
        await Assert.That(capturing.Signatures[0]).IsNotEqualTo(signature)
            .Because("a verified request must receive a fresh timestamp and nonce on the retry.");
    }

    /// <summary>
    /// 构造带互调头的请求
    /// </summary>
    /// <param name="caller">调用方插件标识</param>
    /// <param name="signature">签名头取值</param>
    /// <param name="timestamp">时间戳文本，默认空时取当前时刻</param>
    /// <param name="nonce">随机串文本，默认空时取固定值</param>
    /// <returns>构造好的请求</returns>
    private static HttpRequestMessage CreateRequest(string caller, string signature, string? timestamp = null, string? nonce = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost/furion/demo/api");
        request.Headers.TryAddWithoutValidation(FurionDefaults.PluginCallCallerHeader, caller);
        request.Headers.TryAddWithoutValidation(FurionDefaults.PluginCallDepthHeader, "1");
        request.Headers.TryAddWithoutValidation(FurionDefaults.PluginCallTimestampHeader,
            timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation(FurionDefaults.PluginCallNonceHeader, nonce ?? new string('c', 64));
        request.Headers.TryAddWithoutValidation(FurionDefaults.PluginCallSignatureHeader, signature);
        return request;
    }

    /// <summary>
    /// 构造重试处理器
    /// </summary>
    /// <param name="inner">内部传输处理器</param>
    /// <param name="key">插件调用签名密钥</param>
    /// <returns>重试处理器</returns>
    private static FurionPluginCallRetryHandler CreateHandler(HttpMessageHandler inner, FurionPluginCallKey key) => new(new FurionOptions
    {
        PluginCall = new FurionPluginCallOptions
        {
            EndpointClientRetryCount = 1,
            EndpointClientRetryDelay = TimeSpan.Zero
        }
    }, key)
    { InnerHandler = inner };

    /// <summary>
    /// 记录互调头的传输处理器
    /// </summary>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        /// <summary>
        /// 收到的签名头取值
        /// </summary>
        public List<string> Signatures { get; } = [];

        /// <summary>
        /// 调用次数
        /// </summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Signatures.Add(request.Headers.TryGetValues(FurionDefaults.PluginCallSignatureHeader, out var values)
                ? string.Join(',', values)
                : string.Empty);
            var status = Calls == 1 ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
