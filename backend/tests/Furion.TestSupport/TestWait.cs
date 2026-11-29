// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;

namespace Furion.TestSupport;

/// <summary>
/// 测试等待工具
/// </summary>
/// <remarks>
/// 反复检查条件，直到条件成立或超时，超时抛 <see cref="TimeoutException"/>。
/// 适合等待进程退出、文件解锁、程序集回收这类没有异步通知的条件。
/// 等待异步任务结果时优先用 <see cref="TaskCompletionSource"/>，不要轮询。
/// </remarks>
public static class TestWait
{
    /// <summary>
    /// 轮询间隔
    /// </summary>
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromMilliseconds(20);

    /// <summary>
    /// HTTP 轮询默认上限
    /// </summary>
    private static readonly TimeSpan s_httpPollTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// 轮询直到条件满足或超时
    /// </summary>
    /// <param name="condition">条件断言</param>
    /// <param name="timeout">超时上限</param>
    /// <param name="cancellationToken">取消令牌，传入测试方法注入的 CancellationToken</param>
    /// <exception cref="ArgumentNullException">condition 为 null 时抛出</exception>
    /// <exception cref="TimeoutException">超时未满足时抛出</exception>
    public static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (!condition())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException("Condition was not met within the timeout.");
            }

            await Task.Delay(s_pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 轮询直到异步条件满足或超时
    /// </summary>
    /// <param name="condition">异步条件断言</param>
    /// <param name="timeout">超时上限</param>
    /// <param name="cancellationToken">取消令牌，传入测试方法注入的 CancellationToken</param>
    /// <exception cref="ArgumentNullException">condition 为 null 时抛出</exception>
    /// <exception cref="TimeoutException">超时未满足时抛出</exception>
    public static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (!await condition().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException("Condition was not met within the timeout.");
            }

            await Task.Delay(s_pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 轮询直到请求返回成功状态并返回正文
    /// </summary>
    /// <remarks>
    /// 路由变更可能晚于安装或启动完成，未成功时按轮询间隔重试。
    /// </remarks>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">请求地址</param>
    /// <param name="timeout">超时上限，空时用默认值</param>
    /// <param name="cancellationToken">取消令牌，默认不取消</param>
    /// <returns>成功响应正文</returns>
    /// <exception cref="ArgumentNullException">客户端或地址为空时抛出</exception>
    /// <exception cref="ArgumentException">地址为空或只含空白时抛出</exception>
    /// <exception cref="TimeoutException">超过上限仍未成功时抛出</exception>
    public static async Task<string> ForSuccessAsync(HttpClient client, string url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        var result = await PollAsync(client, url, expectedBody: null, timeout, cancellationToken).ConfigureAwait(false);
        return result.Body;
    }

    /// <summary>
    /// 轮询直到请求返回成功状态且正文等于期望值
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">请求地址</param>
    /// <param name="expected">期望正文</param>
    /// <param name="timeout">超时上限，空时用默认值</param>
    /// <param name="cancellationToken">取消令牌，默认不取消</param>
    /// <returns>实际正文</returns>
    /// <exception cref="ArgumentNullException">客户端、地址或期望正文为空时抛出</exception>
    /// <exception cref="ArgumentException">地址为空或只含空白时抛出</exception>
    /// <exception cref="TimeoutException">超过上限仍未返回期望正文时抛出</exception>
    public static async Task<string> ForBodyAsync(HttpClient client, string url, string expected, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentNullException.ThrowIfNull(expected);
        var result = await PollAsync(client, url, expected, timeout, cancellationToken).ConfigureAwait(false);
        return result.Body;
    }

    /// <summary>
    /// 轮询直到请求返回期望状态码
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">请求地址</param>
    /// <param name="expected">期望状态码</param>
    /// <param name="timeout">超时上限，空时用默认值</param>
    /// <param name="cancellationToken">取消令牌，默认不取消</param>
    /// <returns>期望的状态码</returns>
    /// <exception cref="ArgumentNullException">客户端或地址为空时抛出</exception>
    /// <exception cref="ArgumentException">地址为空或只含空白时抛出</exception>
    /// <exception cref="TimeoutException">超过上限仍未返回期望状态码时抛出</exception>
    public static async Task<HttpStatusCode> ForStatusAsync(HttpClient client, string url, HttpStatusCode expected, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        var deadline = DateTimeOffset.UtcNow + (timeout ?? s_httpPollTimeout);
        HttpStatusCode? lastStatus = null;
        var lastBody = string.Empty;
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
                lastStatus = response.StatusCode;
                if (response.StatusCode == expected)
                {
                    return response.StatusCode;
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(s_pollInterval, cancellationToken).ConfigureAwait(false);
        }

        throw new TimeoutException($"Request '{url}' did not return {expected} within the timeout; last status {lastStatus?.ToString() ?? "none"}; last body {lastBody}.");
    }

    /// <summary>
    /// 轮询请求直到命中成功或期望正文
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">请求地址</param>
    /// <param name="expectedBody">期望正文，空表示只要求成功状态</param>
    /// <param name="timeout">超时上限，空时用默认值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>命中时的状态码与正文</returns>
    /// <exception cref="TimeoutException">超过上限仍未命中时抛出</exception>
    private static async Task<(HttpStatusCode Status, string Body)> PollAsync(HttpClient client, string url, string? expectedBody, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? s_httpPollTimeout);
        HttpStatusCode? lastStatus = null;
        var lastBody = string.Empty;
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
                lastStatus = response.StatusCode;
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                lastBody = body;
                var hit = expectedBody is null
                    ? response.IsSuccessStatusCode
                    : response.StatusCode == HttpStatusCode.OK && string.Equals(body, expectedBody, StringComparison.Ordinal);
                if (hit)
                {
                    return (response.StatusCode, body);
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(s_pollInterval, cancellationToken).ConfigureAwait(false);
        }

        throw new TimeoutException($"Request '{url}' did not return {(expectedBody is null ? "a success status" : "the expected body")} within the timeout; last status {lastStatus?.ToString() ?? "none"}; last body {lastBody}.");
    }
}
