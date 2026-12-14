// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics;

namespace Furion.Samples.RequestMonitor;

/// <summary>
/// 从 ASP.NET Core 请求活动读取观测记录
/// </summary>
/// <remarks>
/// 订阅运行时自带的请求活动源，新版为 <c>Microsoft.AspNetCore</c>。
/// 旧版为 <c>Microsoft.AspNetCore.Hosting</c>。
/// 活动标签缺少状态码或路径时照常记录，不抛出。
/// </remarks>
internal static class RequestTrafficListener
{
    /// <summary>
    /// 宿主请求活动源名称
    /// </summary>
    private static readonly string[] s_hostingActivitySourceNames = ["Microsoft.AspNetCore", "Microsoft.AspNetCore.Hosting"];

    /// <summary>
    /// 请求方法标签名，首个为语义约定名
    /// </summary>
    private const string MethodTagName = "http.request.method";

    /// <summary>
    /// 请求方法标签名，旧版运行时使用
    /// </summary>
    private const string LegacyMethodTagName = "http.method";

    /// <summary>
    /// 请求路径标签名
    /// </summary>
    private const string PathTagName = "url.path";

    /// <summary>
    /// 请求路径标签名，旧版运行时使用
    /// </summary>
    private const string LegacyPathTagName = "http.target";

    /// <summary>
    /// 响应状态码标签名
    /// </summary>
    private const string StatusCodeTagName = "http.response.status_code";

    /// <summary>
    /// 响应状态码标签名，旧版运行时使用
    /// </summary>
    private const string LegacyStatusCodeTagName = "http.status_code";

    /// <summary>
    /// 创建请求观测监听器
    /// </summary>
    /// <param name="store">请求观测存储</param>
    /// <returns>监听器，加入活动源列表后才生效</returns>
    /// <exception cref="ArgumentNullException">存储为空时抛出</exception>
    public static ActivityListener Create(RequestTrafficStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        return new ActivityListener
        {
            ShouldListenTo = static source => Array.IndexOf(s_hostingActivitySourceNames, source.Name) >= 0,
            Sample = static (ref ActivityCreationOptions<ActivityContext> options) => ActivitySamplingResult.AllData,
            SampleUsingParentId = static (ref ActivityCreationOptions<string> options) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => Record(activity, store)
        };
    }

    /// <summary>
    /// 把活动写入存储
    /// </summary>
    /// <param name="activity">已结束的请求活动</param>
    /// <param name="store">请求观测存储</param>
    private static void Record(Activity activity, RequestTrafficStore store)
    {
        try
        {
            if (activity.Kind != ActivityKind.Server)
            {
                return;
            }

            var method = ReadString(activity, MethodTagName, LegacyMethodTagName);
            var path = ReadString(activity, PathTagName, LegacyPathTagName);
            store.Add(
                method ?? "UNKNOWN",
                path ?? activity.DisplayName ?? "/",
                ReadStatusCode(activity),
                activity.Duration.TotalMilliseconds);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// 读取字符串标签
    /// </summary>
    /// <param name="activity">请求活动</param>
    /// <param name="first">首选标签名</param>
    /// <param name="second">备选标签名</param>
    /// <returns>标签值，取不到时为空</returns>
    private static string? ReadString(Activity activity, string first, string second)
    {
        foreach (var tag in activity.TagObjects)
        {
            if (!string.Equals(tag.Key, first, StringComparison.Ordinal) &&
                !string.Equals(tag.Key, second, StringComparison.Ordinal))
            {
                continue;
            }

            return tag.Value as string;
        }

        return null;
    }

    /// <summary>
    /// 读取响应状态码标签
    /// </summary>
    /// <param name="activity">请求活动</param>
    /// <returns>状态码，取不到时为空</returns>
    private static int? ReadStatusCode(Activity activity)
    {
        foreach (var tag in activity.TagObjects)
        {
            if (!string.Equals(tag.Key, StatusCodeTagName, StringComparison.Ordinal) &&
                !string.Equals(tag.Key, LegacyStatusCodeTagName, StringComparison.Ordinal))
            {
                continue;
            }

            return tag.Value switch
            {
                int value => value,
                string text when int.TryParse(text, out var parsed) => parsed,
                _ => null
            };
        }

        return null;
    }
}
