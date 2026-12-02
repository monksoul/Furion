// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 互调客户端的测试便捷扩展
/// </summary>
/// <remarks>
/// 走 <see cref="IFurionPluginEndpointClient.GetClient" /> 链路，不绕过签名与限额。
/// </remarks>
internal static class TestEndpointClientExtensions
{
    /// <summary>
    /// 发送原始 HTTP 请求
    /// </summary>
    /// <remarks>
    /// 响应内容读入内存后才释放命名客户端，返回的响应可安全读出。
    /// </remarks>
    /// <param name="client">互调客户端</param>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="request">HTTP 请求</param>
    /// <param name="completionOption">响应读取方式，默认读取全部内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>HTTP 响应</returns>
    public static async Task<HttpResponseMessage> SendAsync(this IFurionPluginEndpointClient client, string targetPluginId, HttpRequestMessage request, HttpCompletionOption completionOption = HttpCompletionOption.ResponseContentRead, CancellationToken cancellationToken = default)
    {
        using var named = client.GetClient(targetPluginId);
        using var response = await named.SendAsync(request, completionOption, cancellationToken).ConfigureAwait(false);
        var content = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var buffered = new HttpResponseMessage(response.StatusCode)
        {
            Content = new ByteArrayContent(content),
            RequestMessage = response.RequestMessage,
            ReasonPhrase = response.ReasonPhrase,
            Version = response.Version
        };
        foreach (var header in response.Headers)
        {
            _ = buffered.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var header in response.Content.Headers)
        {
            _ = buffered.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        return buffered;
    }

    /// <summary>
    /// GET 并反序列化
    /// </summary>
    /// <typeparam name="T">响应数据类型</typeparam>
    /// <param name="client">互调客户端</param>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="path">路由路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体反序列化结果</returns>
    public static async Task<T> GetAsync<T>(this IFurionPluginEndpointClient client, string targetPluginId, string path, CancellationToken cancellationToken = default)
    {
        using var named = client.GetClient(targetPluginId);
        using var response = await named.GetAsync(path, cancellationToken);
        return await ReadBodyAsync<T>(response.Content, cancellationToken);
    }

    /// <summary>
    /// POST 并反序列化
    /// </summary>
    /// <typeparam name="T">响应数据类型</typeparam>
    /// <param name="client">互调客户端</param>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="path">路由路径</param>
    /// <param name="body">请求体，默认空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体反序列化结果</returns>
    public static async Task<T> PostAsync<T>(this IFurionPluginEndpointClient client, string targetPluginId, string path, object? body = null, CancellationToken cancellationToken = default)
    {
        using var named = client.GetClient(targetPluginId);
        using var response = await named.PostAsJsonAsync(path, body, cancellationToken);
        return await ReadBodyAsync<T>(response.Content, cancellationToken);
    }

    /// <summary>
    /// PUT 并反序列化
    /// </summary>
    /// <typeparam name="T">响应数据类型</typeparam>
    /// <param name="client">互调客户端</param>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="path">路由路径</param>
    /// <param name="body">请求体，默认空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体反序列化结果</returns>
    public static async Task<T> PutAsync<T>(this IFurionPluginEndpointClient client, string targetPluginId, string path, object? body = null, CancellationToken cancellationToken = default)
    {
        using var named = client.GetClient(targetPluginId);
        using var response = await named.PutAsJsonAsync(path, body, cancellationToken);
        return await ReadBodyAsync<T>(response.Content, cancellationToken);
    }

    /// <summary>
    /// DELETE 并反序列化
    /// </summary>
    /// <typeparam name="T">响应数据类型</typeparam>
    /// <param name="client">互调客户端</param>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="path">路由路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体反序列化结果</returns>
    public static async Task<T> DeleteAsync<T>(this IFurionPluginEndpointClient client, string targetPluginId, string path, CancellationToken cancellationToken = default)
    {
        using var named = client.GetClient(targetPluginId);
        using var response = await named.DeleteAsync(path, cancellationToken);
        return await ReadBodyAsync<T>(response.Content, cancellationToken);
    }

    /// <summary>
    /// QUERY 并反序列化
    /// </summary>
    /// <typeparam name="T">响应数据类型</typeparam>
    /// <param name="client">互调客户端</param>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="path">路由路径</param>
    /// <param name="body">请求体，默认空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体反序列化结果</returns>
    public static async Task<T> QueryAsync<T>(this IFurionPluginEndpointClient client, string targetPluginId, string path, object? body = null, CancellationToken cancellationToken = default)
    {
        using var named = client.GetClient(targetPluginId);
        using var request = new HttpRequestMessage(new HttpMethod("QUERY"), path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await named.SendAsync(request, cancellationToken);
        return await ReadBodyAsync<T>(response.Content, cancellationToken);
    }

    /// <summary>
    /// 按 <see cref="HttpClient" /> 语义读取响应体
    /// </summary>
    /// <remarks>
    /// 返回 <c>string</c> 时取原文，其余类型按 JSON 反序列化。
    /// </remarks>
    /// <typeparam name="T">响应数据类型</typeparam>
    /// <param name="content">响应内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体</returns>
    private static async Task<T> ReadBodyAsync<T>(HttpContent content, CancellationToken cancellationToken)
    {
        if (typeof(T) == typeof(string))
        {
            return (T)(object)await content.ReadAsStringAsync(cancellationToken);
        }

        return (await content.ReadFromJsonAsync<T>(cancellationToken))!;
    }
}
