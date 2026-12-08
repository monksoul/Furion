// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Text.Json;

namespace Furion.Diagnose;

/// <summary>
/// 一次管理面读取的状态与异常原因
/// </summary>
/// <param name="Status">响应状态码，请求抛异常时为空</param>
/// <param name="Failure">异常原因，没有异常时为空</param>
internal readonly record struct ManagementRead(HttpStatusCode? Status, string? Failure);

/// <summary>
/// 一次管理面请求的状态码与响应正文
/// </summary>
/// <param name="StatusCode">响应状态码</param>
/// <param name="Body">响应正文原文</param>
internal readonly record struct ToolManagementResponse(HttpStatusCode StatusCode, string Body)
{
    /// <summary>
    /// 响应状态码是否表示成功
    /// </summary>
    public bool IsSuccessStatusCode => (int)StatusCode is >= 200 and <= 299;
}

/// <summary>
/// 宿主管理面的统一请求客户端
/// </summary>
/// <remarks>
/// 每次调用只发一次请求，命令不隐式重试。
/// 安装、升级与重启不是幂等操作，重试由调用方按幂等策略显式决定。
/// </remarks>
internal sealed class ToolManagementClient : IDisposable
{
    /// <summary>
    /// 管理面授权头使用的 Bearer 方案名
    /// </summary>
    private const string BearerScheme = "Bearer";

    /// <summary>
    /// HTTP 客户端
    /// </summary>
    private readonly HttpClient _client;

    /// <summary>
    /// 初始化管理面请求客户端
    /// </summary>
    /// <param name="httpBase">管理面基地址，允许带末尾斜杠</param>
    /// <param name="bearerToken">管理面授权令牌，默认空时不加授权头</param>
    /// <param name="clientTimeout">客户端级请求超时，默认空表示不限时</param>
    /// <exception cref="ArgumentNullException">管理面基地址为空时抛出</exception>
    public ToolManagementClient(string httpBase, string? bearerToken = null, TimeSpan? clientTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(httpBase);
        BaseUrl = httpBase.TrimEnd('/');
        _client = new HttpClient { Timeout = clientTimeout ?? Timeout.InfiniteTimeSpan };
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            _client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", BearerScheme + " " + bearerToken);
        }
    }

    /// <summary>
    /// 去掉末尾斜杠的管理面基地址
    /// </summary>
    public string BaseUrl { get; }

    /// <summary>
    /// 把端点相对路径拼成完整的请求地址
    /// </summary>
    /// <param name="relativePath">以斜杠开头的端点相对路径</param>
    /// <returns>完整的请求地址</returns>
    /// <exception cref="ArgumentNullException">端点相对路径为空时抛出</exception>
    public string Resolve(string relativePath)
    {
        return Resolve(BaseUrl, relativePath);
    }

    /// <summary>
    /// 把基地址与端点相对路径拼成完整的请求地址
    /// </summary>
    /// <param name="httpBase">管理面基地址，允许带末尾斜杠</param>
    /// <param name="relativePath">以斜杠开头的端点相对路径</param>
    /// <returns>完整的请求地址</returns>
    /// <exception cref="ArgumentNullException">基地址或端点相对路径为空时抛出</exception>
    public static string Resolve(string httpBase, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(httpBase);
        ArgumentNullException.ThrowIfNull(relativePath);
        var baseUrl = httpBase.TrimEnd('/');
        return relativePath.Length > 0 && relativePath[0] == '/' ? baseUrl + relativePath : baseUrl + "/" + relativePath;
    }

    /// <summary>
    /// 发送一次管理面请求并读取完整响应正文
    /// </summary>
    /// <remarks>
    /// 每次调用只发送一次请求，不重试。
    /// 网络异常、超时与取消照常抛出。
    /// </remarks>
    /// <param name="method">HTTP 方法</param>
    /// <param name="relativePath">以斜杠开头的端点相对路径，可带查询串</param>
    /// <param name="content">请求正文，空表示无正文</param>
    /// <param name="requestTimeout">单次请求超时，空表示使用客户端级超时</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应状态码与正文</returns>
    /// <exception cref="ArgumentNullException">HTTP 方法或端点相对路径为空时抛出</exception>
    public async Task<ToolManagementResponse> SendAsync(HttpMethod method, string relativePath, HttpContent? content, TimeSpan? requestTimeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        using var request = new HttpRequestMessage(method, Resolve(relativePath));
        if (content is not null)
        {
            request.Content = content;
        }

        CancellationTokenSource? timeoutSource = null;
        try
        {
            var requestToken = cancellationToken;
            if (requestTimeout is { } timeout)
            {
                timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutSource.CancelAfter(timeout);
                requestToken = timeoutSource.Token;
            }

            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(requestToken).ConfigureAwait(false);
            return new ToolManagementResponse(response.StatusCode, body);
        }
        finally
        {
            timeoutSource?.Dispose();
        }
    }

    /// <summary>
    /// 发送一次 GET 请求并读取完整响应正文
    /// </summary>
    /// <param name="relativePath">以斜杠开头的端点相对路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应状态码与正文</returns>
    /// <exception cref="ArgumentNullException">端点相对路径为空时抛出</exception>
    public Task<ToolManagementResponse> GetAsync(string relativePath, CancellationToken cancellationToken)
    {
        return SendAsync(HttpMethod.Get, relativePath, null, null, cancellationToken);
    }

    /// <summary>
    /// 拉取一个 JSON 端点并交给回调解析
    /// </summary>
    /// <remarks>
    /// 网络失败与解析失败时返回原因，不抛出。
    /// 取消照常向上抛出。
    /// </remarks>
    /// <param name="relativePath">以斜杠开头的端点相对路径</param>
    /// <param name="handle">解析回调</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应状态码或失败原因</returns>
    /// <exception cref="ArgumentNullException">端点相对路径或解析回调为空时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task<ManagementRead> TryReadJsonAsync(string relativePath, Action<JsonDocument> handle, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handle);
        try
        {
            var response = await GetAsync(relativePath, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new ManagementRead(response.StatusCode, null);
            }

            using var document = JsonDocument.Parse(response.Body);
            handle(document);
            return new ManagementRead(response.StatusCode, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidOperationException or KeyNotFoundException)
        {
            return new ManagementRead(null, exception.GetType().Name + ": " + exception.Message);
        }
    }

    /// <summary>
    /// 读取成功回执里的插件链
    /// </summary>
    /// <param name="body">响应体文本</param>
    /// <returns>插件标识清单，无可读内容时为空</returns>
    public static IReadOnlyList<string> ReadPluginChain(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("plugins", out var plugins)
                || plugins.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return [.. plugins.EnumerateArray().Where(static item => item.ValueKind == JsonValueKind.String).Select(static item => item.GetString()!)];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// 宿主错误响应里的结构化细节
    /// </summary>
    /// <param name="Detail">稳定英文原因</param>
    /// <param name="TraceId">宿主追踪标识</param>
    /// <param name="State">宿主返回的状态片段</param>
    /// <param name="Details">宿主返回的扩展细节</param>
    internal sealed record HostErrorDetails(string? Detail, string? TraceId, string? State, JsonElement? Details);

    /// <summary>
    /// 读取宿主错误响应里的结构化细节
    /// </summary>
    /// <param name="body">响应正文</param>
    /// <returns>读到的细节，取不到时为空记录</returns>
    public static HostErrorDetails ReadHostErrorDetails(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return new HostErrorDetails(null, null, null, null);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new HostErrorDetails(null, null, null, null);
            }

            var root = document.RootElement;
            var detail = ReadString(root, "detail");
            var traceId = ReadString(root, "traceId");
            var state = ReadString(root, "state");
            JsonElement? details = null;
            if (root.TryGetProperty("details", out var detailsValue) && detailsValue.ValueKind != JsonValueKind.Null)
            {
                details = detailsValue.Clone();
            }
            return new HostErrorDetails(detail, traceId, state, details);
        }
        catch (JsonException)
        {
            return new HostErrorDetails(null, null, null, null);
        }
    }

    /// <summary>
    /// 读取字符串字段
    /// </summary>
    /// <param name="root">响应根节点</param>
    /// <param name="property">字段名</param>
    /// <returns>非空字符串，缺省或类型不符时为空</returns>
    private static string? ReadString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    /// <summary>
    /// 读取宿主错误响应里的稳定错误码
    /// </summary>
    /// <remarks>
    /// 只读取响应正文里的 <c>code</c> 字段，取不到时返回空。
    /// 回退错误码由调用方按自己的错误码族决定。
    /// </remarks>
    /// <param name="body">响应正文</param>
    /// <returns>宿主登记的错误码，取不到时为空</returns>
    public static string? ReadHostErrorCode(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind is JsonValueKind.Object
                && document.RootElement.TryGetProperty("code", out var code)
                && code.ValueKind is JsonValueKind.String
                && code.GetString() is { Length: > 0 } value)
            {
                return value;
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
    }
}
