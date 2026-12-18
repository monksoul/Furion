// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件调用幂等感知重试处理器
/// </summary>
/// <remarks>
/// 只重试幂等方法 GET、PUT、DELETE、QUERY，POST 等不重试。
/// 只重试临时失败，即 408、429、500、502、503、504 和网络异常。
/// 重试时重算时间戳、随机串与签名，耗尽后返回最后一次响应。
/// </remarks>
internal sealed class FurionPluginCallRetryHandler : DelegatingHandler
{
    /// <summary>
    /// 瞬态失败状态码集合
    /// </summary>
    private static readonly FrozenSet<HttpStatusCode> s_transientStatuses = FrozenSet.ToFrozenSet([HttpStatusCode.RequestTimeout, HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout]);

    /// <summary>
    /// 大脑配置选项
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 插件调用签名密钥
    /// </summary>
    private readonly FurionPluginCallKey _key;

    /// <summary>
    /// 签名请求体上限
    /// </summary>
    private readonly long _maxBodyBytes;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化重试处理器
    /// </summary>
    /// <param name="options">大脑配置选项</param>
    /// <param name="key">插件调用签名密钥</param>
    /// <param name="timeProvider">时钟，默认空时使用系统时钟</param>
    /// <exception cref="ArgumentNullException">配置选项或签名密钥为空时抛出</exception>
    public FurionPluginCallRetryHandler(FurionOptions options, FurionPluginCallKey key, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(key);
        _options = options;
        _key = key;
        _maxBodyBytes = options.PluginCall.EndpointClientMaxBodyBytes;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 原签名不成立时不代为重签，也不重试。
    /// </remarks>
    /// <exception cref="ArgumentNullException">请求为空时抛出</exception>
    /// <exception cref="HttpRequestException">网络异常且重试耗尽时抛出</exception>
    /// <exception cref="OperationCanceledException">请求取消，或超时重试耗尽时抛出</exception>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var maxAttempts = Math.Max(1, _options.PluginCall.EndpointClientRetryCount + 1);
        if (maxAttempts <= 1 || !IsIdempotent(request.Method))
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        var signed = request.Headers.Contains(FurionDefaults.PluginCallSignatureHeader);
        string? bodyHash = null;
        if (signed)
        {
            bodyHash = await FurionPluginCallProtocol.ComputeBodySha256Async(request.Content, _maxBodyBytes, cancellationToken).ConfigureAwait(false);
            if (!CanResign(request, bodyHash))
            {
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
        }
        else if (request.Content is not null)
        {
            await request.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
        }

        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (signed)
            {
                Resign(request, bodyHash!);
            }

            try
            {
                var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (!IsTransient(response.StatusCode) || attempt >= maxAttempts)
                {
                    return response;
                }

                response.Dispose();
            }
            catch (HttpRequestException) when (attempt < maxAttempts)
            {
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < maxAttempts)
            {
            }

            if (attempt < maxAttempts && _options.PluginCall.EndpointClientRetryDelay > TimeSpan.Zero)
            {
                await Task.Delay(_options.PluginCall.EndpointClientRetryDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 为一次重试重算并写回互调签名头
    /// </summary>
    /// <param name="request">待发送请求</param>
    /// <param name="bodyHash">请求体摘要</param>
    private void Resign(HttpRequestMessage request, string bodyHash)
    {
        var caller = ReadHeader(request, FurionDefaults.PluginCallCallerHeader);
        var tenant = ReadHeader(request, FurionDefaults.TenantHeaderName);
        var depth = ReadHeader(request, FurionDefaults.PluginCallDepthHeader);
        var timestamp = FurionPluginCallProtocol.CreateTimestamp(_timeProvider);
        var nonce = FurionPluginCallProtocol.CreateNonce();
        var pathAndQuery = request.RequestUri?.PathAndQuery ?? "/";
        var payload = FurionPluginCallProtocol.BuildPayload(caller, tenant, depth, timestamp, nonce, request.Method.Method, pathAndQuery, bodyHash);
        SetHeader(request, FurionDefaults.PluginCallTimestampHeader, timestamp);
        SetHeader(request, FurionDefaults.PluginCallNonceHeader, nonce);
        SetHeader(request, FurionDefaults.PluginCallSignatureHeader, _key.Sign(caller, payload));
    }

    /// <summary>
    /// 判断请求能否按原调用方身份重签
    /// </summary>
    /// <remarks>
    /// 原签名必须是主密钥为该调用方签出的真签名。
    /// </remarks>
    /// <param name="request">待发送请求</param>
    /// <param name="bodyHash">请求体摘要</param>
    /// <returns>可重签时返回真</returns>
    private bool CanResign(HttpRequestMessage request, string bodyHash)
    {
        var caller = ReadHeader(request, FurionDefaults.PluginCallCallerHeader);
        if (string.IsNullOrWhiteSpace(caller))
        {
            return false;
        }

        var tenant = ReadHeader(request, FurionDefaults.TenantHeaderName);
        var depth = ReadHeader(request, FurionDefaults.PluginCallDepthHeader);
        var timestamp = ReadHeader(request, FurionDefaults.PluginCallTimestampHeader);
        var nonce = ReadHeader(request, FurionDefaults.PluginCallNonceHeader);
        var signature = ReadHeader(request, FurionDefaults.PluginCallSignatureHeader);
        var pathAndQuery = request.RequestUri?.PathAndQuery ?? "/";
        var payload = FurionPluginCallProtocol.BuildPayload(caller, tenant, depth, timestamp, nonce,
            request.Method.Method, pathAndQuery, bodyHash);
        return _key.Verify(caller, payload, signature);
    }

    /// <summary>
    /// 读取请求头文本
    /// </summary>
    /// <param name="request">请求</param>
    /// <param name="name">头名</param>
    /// <returns>头值，缺失时为空串</returns>
    private static string ReadHeader(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var values) ? string.Join(',', values) : string.Empty;

    /// <summary>
    /// 覆盖写入请求头
    /// </summary>
    /// <param name="request">请求</param>
    /// <param name="name">头名</param>
    /// <param name="value">头值</param>
    private static void SetHeader(HttpRequestMessage request, string name, string value)
    {
        request.Headers.Remove(name);
        request.Headers.TryAddWithoutValidation(name, value);
    }

    /// <summary>
    /// 判断方法是否幂等
    /// </summary>
    /// <param name="method">HTTP 方法</param>
    /// <returns>幂等时返回真</returns>
    private static bool IsIdempotent(HttpMethod method) => method == HttpMethod.Get || method == HttpMethod.Put || method == HttpMethod.Delete || method == FurionPluginEndpointClient.QueryMethod;

    /// <summary>
    /// 判断状态码是否瞬态失败
    /// </summary>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <returns>瞬态失败时返回真</returns>
    private static bool IsTransient(HttpStatusCode statusCode) => s_transientStatuses.Contains(statusCode);
}
