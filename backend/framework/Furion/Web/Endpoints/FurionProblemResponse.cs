// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Responses;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Web.Endpoints;

/// <summary>
/// 按问题详情格式统一写出错误响应
/// </summary>
/// <remarks>
/// 正文是原生 ProblemDetails，附加稳定错误码、插件标识、追踪标识与字段细节。
/// 不依赖请求容器里的服务，各类错误响应按同一结构写出。
/// </remarks>
internal static class FurionProblemResponse
{
    /// <summary>
    /// 问题类型地址前缀
    /// </summary>
    private const string StatusTypePrefix = "https://httpstatuses.io/";

    /// <summary>
    /// 稳定错误码扩展字段名
    /// </summary>
    private const string ErrorCodeExtension = "code";

    /// <summary>
    /// 归属插件扩展字段名
    /// </summary>
    private const string PluginIdExtension = "pluginId";

    /// <summary>
    /// 请求追踪标识扩展字段名
    /// </summary>
    private const string TraceIdExtension = "traceId";

    /// <summary>
    /// 补充字段信息扩展字段名
    /// </summary>
    private const string DetailsExtension = "details";

    /// <summary>
    /// 构造问题详情
    /// </summary>
    /// <remarks>
    /// 扩展字段有值才写出。
    /// </remarks>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <param name="errorCode">稳定错误码</param>
    /// <param name="title">问题标题，默认取错误码</param>
    /// <param name="detail">问题详情，默认空</param>
    /// <param name="pluginId">归属插件标识，默认空表示大脑自身</param>
    /// <param name="instance">本次请求的路径，默认空</param>
    /// <param name="traceId">请求追踪标识，默认空</param>
    /// <param name="details">补充字段信息，默认空</param>
    /// <returns>问题详情</returns>
    /// <exception cref="ArgumentNullException">错误码为空时抛出</exception>
    /// <exception cref="ArgumentException">错误码为空或只含空白时抛出</exception>
    internal static ProblemDetails Create(
        int statusCode,
        string errorCode,
        string? title = null,
        string? detail = null,
        string? pluginId = null,
        string? instance = null,
        string? traceId = null,
        object? details = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        var problem = new ProblemDetails
        {
            Type = StatusTypePrefix + statusCode,
            Title = title ?? errorCode,
            Status = statusCode,
            Detail = detail,
            Instance = instance,
            Extensions = { [ErrorCodeExtension] = errorCode }
        };
        if (!string.IsNullOrEmpty(pluginId))
        {
            problem.Extensions[PluginIdExtension] = pluginId;
        }

        if (!string.IsNullOrEmpty(traceId))
        {
            problem.Extensions[TraceIdExtension] = traceId;
        }

        if (details is not null)
        {
            problem.Extensions[DetailsExtension] = details;
        }

        return problem;
    }

    /// <summary>
    /// 按状态码、错误码与消息写出问题详情
    /// </summary>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <param name="errorCode">稳定错误码，没有专门错误码时与标题相同</param>
    /// <param name="title">问题的一句话标题，默认取错误码</param>
    /// <param name="detail">问题详情，默认空</param>
    /// <param name="pluginId">归属插件标识，默认空表示大脑自身</param>
    /// <param name="instance">本次请求的路径，默认空</param>
    /// <param name="details">补充字段信息，默认空</param>
    /// <param name="cancellationToken">取消令牌，默认不取消</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文或错误码为空时抛出</exception>
    /// <exception cref="ArgumentException">错误码为空或只含空白时抛出</exception>
    public static async Task WriteAsync(
        HttpContext httpContext,
        int statusCode,
        string errorCode,
        string? title = null,
        string? detail = null,
        string? pluginId = null,
        string? instance = null,
        object? details = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var problem = Create(statusCode, errorCode, title, detail, pluginId, instance, httpContext.TraceIdentifier, details);
        httpContext.Response.StatusCode = statusCode;
        var problemDetailsService = httpContext.RequestServices?.GetService<IProblemDetailsService>();
        if (problemDetailsService is not null)
        {
            var context = new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problem,
            };
            if (await problemDetailsService.TryWriteAsync(context).ConfigureAwait(false))
            {
                return;
            }
        }

        await httpContext.Response.WriteAsJsonAsync(problem, FurionJsonSerializer.PlatformOptions, "application/problem+json", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 按参数绑定失败写出问题详情
    /// </summary>
    /// <remarks>
    /// 插件标识取端点归属插件。
    /// </remarks>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    internal static Task WriteBindingFailureAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var pluginId = httpContext.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId;
        return WriteAsync(
            httpContext,
            StatusCodes.Status400BadRequest,
            FurionDefaults.PluginEndpointInvalidRequestCode,
            ReasonPhrase(StatusCodes.Status400BadRequest),
            "The request could not be bound to the endpoint handler parameters.",
            pluginId,
            httpContext.Request.Path,
            details: null,
            cancellationToken: httpContext.RequestAborted);
    }

    /// <summary>
    /// 按业务异常写出问题详情
    /// </summary>
    /// <remarks>
    /// 插件标识优先取异常自带的来源插件，为空时用端点归属插件。
    /// 响应已开始写出时不得调用，由调用方继续抛出。
    /// </remarks>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="exception">业务异常</param>
    /// <param name="fallbackPluginId">端点归属插件标识</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文或业务异常为空时抛出</exception>
    internal static Task WriteExceptionAsync(HttpContext httpContext, FurionException exception, string? fallbackPluginId)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);
        var pluginId = exception.SourcePluginId ?? fallbackPluginId;
        var status = ResolveStatusCode(exception);
        return WriteAsync(
            httpContext,
            status,
            FurionErrorCodes.Resolve(pluginId, exception),
            ReasonPhrase(status),
            exception.Message,
            pluginId,
            httpContext.Request.Path,
            ResolveDetails(exception),
            httpContext.RequestAborted);
    }

    /// <summary>
    /// 取业务异常对应的状态码
    /// </summary>
    /// <param name="exception">业务异常</param>
    /// <returns>HTTP 状态码</returns>
    internal static int ResolveStatusCode(FurionException exception) => exception.Details switch
    {
        FurionResourceDenial denial => denial.StatusCode,
        _ => StatusCodes.Status400BadRequest
    };

    /// <summary>
    /// 取业务异常附带的字段细节
    /// </summary>
    /// <param name="exception">业务异常</param>
    /// <returns>字段细节，没有时为空</returns>
    internal static object? ResolveDetails(FurionException exception) => exception.Details switch
    {
        FurionResourceDenial denial => new { field = denial.Field },
        _ => null
    };

    /// <summary>
    /// 取状态码对应的标准原因短语
    /// </summary>
    /// <param name="status">HTTP 状态码</param>
    /// <returns>原因短语</returns>
    internal static string ReasonPhrase(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "Bad Request",
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status409Conflict => "Conflict",
        _ => "Error"
    };
}
