// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件互调命名客户端的传输处理器
/// </summary>
/// <remarks>
/// 调用方按标准 HTTP 客户端语义使用。
/// 请求地址必须落在目标插件的公开前缀内，绝对地址只取相对路径与查询串，越界失败。
/// </remarks>
/// <param name="owner">互调客户端</param>
/// <param name="targetPluginId">目标插件标识</param>
/// <param name="scope">目标插件的公开前缀地址</param>
/// <param name="maxBodyBytes">请求体字节上限</param>
/// <param name="maxResponseBytes">响应体字节上限</param>
internal sealed class FurionPluginCallHandler(
    FurionPluginEndpointClient owner,
    string targetPluginId,
    Uri scope,
    long maxBodyBytes,
    long maxResponseBytes) : HttpMessageHandler
{
    /// <summary>
    /// 发送请求
    /// </summary>
    /// <param name="request">HTTP 请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>HTTP 响应</returns>
    /// <exception cref="ArgumentNullException">请求为空时抛出</exception>
    /// <exception cref="ArgumentException">请求地址为空或越出目标插件前缀时抛出</exception>
    /// <exception cref="FurionPluginEndpointException">请求体超过上限时抛出</exception>
    /// <exception cref="FurionPluginCallException">返回非 2xx 或响应体超过上限时抛出</exception>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var declaredBodyLength = request.Content?.Headers.ContentLength;
        if (declaredBodyLength is > 0 && declaredBodyLength > maxBodyBytes)
        {
            throw FurionPluginEndpointException.BodyTooLarge(maxBodyBytes);
        }

        var relativePath = ResolveRelativePath(request.RequestUri);
        var forwarded = Clone(request);
        var response = await owner.SendFromClientAsync(targetPluginId, forwarded, relativePath, cancellationToken)
            .ConfigureAwait(false);
        var declaredLength = response.Content.Headers.ContentLength;
        if (declaredLength is > 0 && declaredLength > maxResponseBytes)
        {
            response.Dispose();
            throw FurionPluginCallException.ResponseTooLarge(maxResponseBytes);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            FurionPluginEndpointClient.ThrowIfNotSuccess(targetPluginId, json, response);
            return response;
        }
    }

    /// <summary>
    /// 复制请求供内层客户端再次发送
    /// </summary>
    /// <remarks>
    /// 请求体按引用共享，不复制内容。
    /// </remarks>
    /// <param name="request">外层请求</param>
    /// <returns>可直接发送的副本</returns>
    private static HttpRequestMessage Clone(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Content = request.Content,
            Version = request.Version,
            VersionPolicy = request.VersionPolicy
        };

        foreach (var header in request.Headers)
        {
            _ = clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var option in request.Options)
        {
            ((IDictionary<string, object?>)clone.Options)[option.Key] = option.Value;
        }

        return clone;
    }

    /// <summary>
    /// 解析相对目标前缀的请求目标
    /// </summary>
    /// <param name="requestUri">请求地址</param>
    /// <returns>相对路径与查询串</returns>
    /// <exception cref="ArgumentException">请求地址为空，或不在目标插件前缀内时抛出</exception>
    private string ResolveRelativePath(Uri? requestUri)
    {
        var uri = requestUri ?? throw new ArgumentException("Invalid relative path.", nameof(requestUri));
        var relative = uri.IsAbsoluteUri ? ResolveFromAbsolute(uri) : uri.OriginalString;
        return string.IsNullOrWhiteSpace(relative)
            ? throw new ArgumentException("Invalid relative path.", nameof(requestUri))
            : relative;
    }

    /// <summary>
    /// 从绝对地址取相对目标前缀的路径与查询串
    /// </summary>
    /// <param name="uri">绝对地址</param>
    /// <returns>相对路径与查询串</returns>
    /// <exception cref="ArgumentException">地址不在目标插件前缀内时抛出</exception>
    private string ResolveFromAbsolute(Uri uri)
    {
        var scopePath = scope.AbsolutePath.TrimEnd('/');
        if (!uri.AbsolutePath.Equals(scopePath, StringComparison.Ordinal)
            && !uri.AbsolutePath.StartsWith(scopePath + "/", StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid relative path.", nameof(uri));
        }

        return uri.AbsolutePath[scopePath.Length..].TrimStart('/') + uri.Query;
    }
}
