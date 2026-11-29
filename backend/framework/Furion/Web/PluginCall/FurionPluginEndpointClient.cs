// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using System.Globalization;
using System.Net.Http.Headers;

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件端点调用客户端
/// </summary>
/// <remarks>
/// 路由拼在目标插件公开前缀下，出站请求自动带上调用方标识、租户、深度与签名。
/// 接收端凭签名确定调用方，响应体不做强类型反序列化，由调用方自行读取。
/// </remarks>
internal sealed class FurionPluginEndpointClient : IFurionPluginEndpointClient
{
    /// <summary>
    /// QUERY 方法
    /// </summary>
    /// <remarks>
    /// 清单端点声明支持的 HTTP 方法。
    /// </remarks>
    internal static readonly HttpMethod QueryMethod = new("QUERY");

    /// <summary>
    /// 解析目标插件公开前缀体的委托
    /// </summary>
    private readonly Func<string, string> _resolvePrefixBody;

    /// <summary>
    /// 调用方插件标识
    /// </summary>
    private readonly string _callerPluginId;

    /// <summary>
    /// 基地址
    /// </summary>
    private readonly string _baseUrl;

    /// <summary>
    /// HTTP 客户端
    /// </summary>
    private readonly HttpClient _client;

    /// <summary>
    /// 插件调用密钥
    /// </summary>
    private readonly FurionPluginCallKey _key;

    /// <summary>
    /// 调用链深度
    /// </summary>
    private readonly FurionPluginCallDepth _depth;

    /// <summary>
    /// 租户上下文
    /// </summary>
    private readonly IFurionTenant? _tenant;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 请求体字节上限
    /// </summary>
    private readonly long _maxBodyBytes;

    /// <summary>
    /// 响应体字节上限
    /// </summary>
    private readonly long _maxResponseBytes;

    /// <summary>
    /// 按目标插件缓存的命名客户端处理器
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionPluginCallHandler> _handlers = new(StringComparer.Ordinal);

    /// <summary>
    /// 已缓存的命名客户端处理器数量
    /// </summary>
    internal int CachedHandlerCount => _handlers.Count;

    /// <summary>
    /// 命名客户端处理器缓存上限
    /// </summary>
    /// <remarks>
    /// 丢弃处理器不影响在途请求。
    /// </remarks>
    internal const int MaxCachedHandlers = 256;

    /// <summary>
    /// 初始化插件端点调用客户端
    /// </summary>
    /// <remarks>
    /// 调用方标识只表达身份不参与路由。
    /// </remarks>
    /// <param name="resolvePrefixBody">按目标插件标识解析公开前缀体的委托</param>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <param name="baseUrl">宿主监听基地址</param>
    /// <param name="client">HTTP 客户端，由客户端工厂创建</param>
    /// <param name="key">插件调用密钥</param>
    /// <param name="depth">调用链深度</param>
    /// <param name="tenant">租户上下文，默认空，为空时不带租户头</param>
    /// <param name="timeProvider">时钟，默认空时使用系统时钟</param>
    /// <param name="maxBodyBytes">请求体字节上限，默认 1048576 字节</param>
    /// <param name="maxResponseBytes">响应体字节上限，默认 1048576 字节</param>
    /// <exception cref="ArgumentNullException">调用方标识、基地址、客户端、密钥或深度为空时抛出</exception>
    /// <exception cref="ArgumentException">调用方标识或基地址为空或只含空白时抛出</exception>
    public FurionPluginEndpointClient(Func<string, string> resolvePrefixBody, string callerPluginId, string baseUrl, HttpClient client, FurionPluginCallKey key, FurionPluginCallDepth depth, IFurionTenant? tenant = null, TimeProvider? timeProvider = null, long maxBodyBytes = 1024 * 1024, long maxResponseBytes = 1024 * 1024)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callerPluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(depth);
        _resolvePrefixBody = resolvePrefixBody;
        _callerPluginId = callerPluginId;
        _baseUrl = baseUrl.TrimEnd('/');
        _client = client;
        _key = key;
        _depth = depth;
        _tenant = tenant;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _maxBodyBytes = maxBodyBytes;
        _maxResponseBytes = maxResponseBytes;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 缓冲模式下非 2xx 响应转成调用异常，流式模式原样返回状态码与内容。
    /// </remarks>
    /// <exception cref="ArgumentNullException">请求为空时抛出</exception>
    public async Task<HttpResponseMessage> SendAsync(string targetPluginId, HttpRequestMessage request, HttpCompletionOption completionOption = HttpCompletionOption.ResponseContentRead, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = BuildUri(targetPluginId, request.RequestUri?.ToString());
        request.RequestUri = target;
        await SignAsync(request, target, cancellationToken);
        var response = await SendAndMeasureAsync(request, completionOption, cancellationToken);

        if (completionOption is HttpCompletionOption.ResponseContentRead && !response.IsSuccessStatusCode)
        {
            try
            {
                var json = await ReadBoundedStringAsync(response.Content, cancellationToken);
                ThrowIfNotSuccess(targetPluginId, json, response);
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }

        return response;
    }

    /// <summary>
    /// 发送 HTTP 请求并记录调用指标
    /// </summary>
    /// <param name="request">HTTP 请求</param>
    /// <param name="completionOption">响应读取方式</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>HTTP 响应</returns>
    private async Task<HttpResponseMessage> SendAndMeasureAsync(HttpRequestMessage request, HttpCompletionOption completionOption, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var response = await _client.SendAsync(request, completionOption, cancellationToken);
            FurionMetrics.PluginCallTotal.Add(1);
            return response;
        }
        catch (Exception)
        {
            FurionMetrics.PluginCallFailed.Add(1);
            throw;
        }
        finally
        {
            FurionMetrics.PluginCallDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
    }

    /// <inheritdoc />
    public HttpClient GetClient(string targetPluginId)
    {
        var scope = BuildUri(targetPluginId, null);
        if (_handlers.Count >= MaxCachedHandlers && !_handlers.ContainsKey(targetPluginId))
        {
            _handlers.Clear();
        }

        var handler = _handlers.GetOrAdd(
            targetPluginId,
            target => new FurionPluginCallHandler(this, target, BuildUri(target, null), _maxBodyBytes, _maxResponseBytes));
        return new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = scope,
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    /// <summary>
    /// 供命名客户端处理器调用的发送入口
    /// </summary>
    /// <remarks>
    /// 目标地址由归属插件的公开前缀重新拼装，调用方给的绝对地址只取相对路径。
    /// </remarks>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="request">HTTP 请求</param>
    /// <param name="relativePath">相对目标前缀的路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>HTTP 响应</returns>
    internal async Task<HttpResponseMessage> SendFromClientAsync(string targetPluginId, HttpRequestMessage request, string relativePath, CancellationToken cancellationToken)
    {
        var target = BuildUri(targetPluginId, relativePath);
        request.RequestUri = target;
        await SignAsync(request, target, cancellationToken).ConfigureAwait(false);
        return await SendAndMeasureAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 把非 2xx 响应转成调用异常
    /// </summary>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="json">响应体文本</param>
    /// <param name="response">HTTP 响应</param>
    /// <exception cref="FurionPluginCallException">响应状态码不在 2xx 范围内时抛出</exception>
    internal static void ThrowIfNotSuccess(string targetPluginId, string json, HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            var message = ExtractProblemMessage(json) ?? response.ReasonPhrase ?? string.Empty;
            throw FurionPluginCallException.RemoteFailure(targetPluginId, (int)response.StatusCode, message);
        }
    }

    /// <summary>
    /// 提取问题详情中的可读消息
    /// </summary>
    /// <param name="json">响应体文本</param>
    /// <returns>消息，解析不到返回空</returns>
    private static string? ExtractProblemMessage(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var property in new[] { "message", "detail", "title" })
            {
                if (root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString();
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 读取响应体为字符串
    /// </summary>
    /// <remarks>
    /// 超过上限即停止读取并抛出异常。
    /// </remarks>
    /// <param name="content">响应内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体文本</returns>
    /// <exception cref="FurionPluginCallException">响应体字节数超限时抛出</exception>
    private async Task<string> ReadBoundedStringAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is { } declared && declared > _maxResponseBytes)
        {
            throw FurionPluginCallException.ResponseTooLarge(_maxResponseBytes);
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                total += read;
                if (total > _maxResponseBytes)
                {
                    throw FurionPluginCallException.ResponseTooLarge(_maxResponseBytes);
                }

                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)total);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    /// <summary>
    /// 附加调用方标识与插件调用签名
    /// </summary>
    /// <remarks>
    /// 签名头一律覆盖写入，存在租户时才携带租户头。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="target">目标地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task SignAsync(HttpRequestMessage request, Uri target, CancellationToken cancellationToken)
    {
        var tenant = _tenant?.TenantId;
        var bodyHash = await FurionPluginCallProtocol.ComputeBodySha256Async(request.Content, _maxBodyBytes, cancellationToken);
        var timestamp = FurionPluginCallProtocol.CreateTimestamp(_timeProvider);
        var nonce = FurionPluginCallProtocol.CreateNonce();
        var depth = (_depth.Current + 1).ToString(CultureInfo.InvariantCulture);
        var payload = FurionPluginCallProtocol.BuildPayload(_callerPluginId, tenant ?? string.Empty, depth, timestamp, nonce, request.Method.Method, target.PathAndQuery, bodyHash);
        SetHeader(request.Headers, FurionDefaults.PluginCallCallerHeader, _callerPluginId);
        if (!string.IsNullOrEmpty(tenant))
        {
            SetHeader(request.Headers, FurionDefaults.TenantHeaderName, tenant);
        }

        SetHeader(request.Headers, FurionDefaults.PluginCallDepthHeader, depth);
        SetHeader(request.Headers, FurionDefaults.PluginCallTimestampHeader, timestamp);
        SetHeader(request.Headers, FurionDefaults.PluginCallNonceHeader, nonce);
        SetHeader(request.Headers, FurionDefaults.PluginCallSignatureHeader, _key.Sign(_callerPluginId, payload));
    }

    /// <summary>
    /// 覆盖写入请求头
    /// </summary>
    /// <param name="headers">请求头集合</param>
    /// <param name="name">头名</param>
    /// <param name="value">头值</param>
    private static void SetHeader(HttpRequestHeaders headers, string name, string value)
    {
        headers.Remove(name);
        _ = headers.TryAddWithoutValidation(name, value);
    }

    /// <summary>
    /// 校验目标插件标识
    /// </summary>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <exception cref="ArgumentNullException">目标插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">目标插件标识为空或只含空白，或不符合插件标识规则时抛出</exception>
    /// <exception cref="FurionPluginCallException">目标插件即调用方自身时抛出</exception>
    private void ValidateTarget(string targetPluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPluginId);
        if (!FurionPluginCallProtocol.IsValidTargetPluginId(targetPluginId))
        {
            throw new ArgumentException("Target plugin id is invalid.", nameof(targetPluginId));
        }

        if (string.Equals(targetPluginId, _callerPluginId, StringComparison.Ordinal))
        {
            throw FurionPluginCallException.SelfCall(_callerPluginId);
        }
    }

    /// <summary>
    /// 拼接目标插件路由完整地址
    /// </summary>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="path">路由路径</param>
    /// <returns>完整地址</returns>
    /// <exception cref="ArgumentNullException">目标插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">目标插件标识非法或路由路径非法时抛出</exception>
    /// <exception cref="FurionPluginCallException">目标插件即调用方自身时抛出</exception>
    private Uri BuildUri(string targetPluginId, string? path)
    {
        ValidateTarget(targetPluginId);
        var relative = (path ?? string.Empty).Replace('\\', '/').TrimStart('/');
        if (relative.Length > 0 && !FurionPluginPaths.IsSafeUrlPath(relative))
        {
            throw new ArgumentException("Invalid relative path.", nameof(path));
        }

        var prefixBody = _resolvePrefixBody(targetPluginId);
        var target = new Uri(string.IsNullOrEmpty(prefixBody) ? _baseUrl + "/" + relative : _baseUrl + "/" + prefixBody + "/" + relative);
        if (!string.IsNullOrEmpty(prefixBody))
        {
            var scope = "/" + prefixBody.Trim('/');
            if (!target.AbsolutePath.Equals(scope, StringComparison.Ordinal)
                && !target.AbsolutePath.StartsWith(scope + "/", StringComparison.Ordinal))
            {
                throw new ArgumentException("Invalid relative path.", nameof(path));
            }
        }

        return target;
    }
}
