// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Samples.RequestMonitor;

/// <summary>
/// 一次 HTTP 请求的观测记录
/// </summary>
/// <param name="TimestampUtc">请求结束的协调世界时时间</param>
/// <param name="Method">HTTP 方法</param>
/// <param name="Path">请求路径</param>
/// <param name="StatusCode">响应状态码，取不到时为空</param>
/// <param name="DurationMilliseconds">请求耗时毫秒</param>
public sealed record RequestObservation(
    DateTimeOffset TimestampUtc,
    string Method,
    string Path,
    int? StatusCode,
    double DurationMilliseconds);

/// <summary>
/// 观测计数快照
/// </summary>
/// <param name="Total">请求总数</param>
/// <param name="Slow">耗时达到慢请求阈值的请求数</param>
/// <param name="ByMethod">按 HTTP 方法计数</param>
/// <param name="ByStatusClass">按状态码每百位分组，如 2xx 与 unknown</param>
/// <param name="Recent">最近请求，最新在前</param>
public sealed record RequestTrafficSnapshot(
    long Total,
    long Slow,
    IReadOnlyDictionary<string, int> ByMethod,
    IReadOnlyDictionary<string, int> ByStatusClass,
    IReadOnlyList<RequestObservation> Recent);
