// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件端点返回值归一
/// </summary>
/// <remarks>
/// 把插件端点的返回值转成 HTTP 响应，空值返回 204，已实现的结果原样放行。
/// 字符串回写 text/plain，流与字节数组按二进制，其余转 JSON。
/// 成功结果不强制包信封，参数绑定失败改写为带稳定错误码的问题详情。
/// </remarks>
internal static class FurionPluginResultFilter
{
    /// <summary>
    /// 包装端点过滤管线
    /// </summary>
    /// <param name="next">后续过滤委托</param>
    /// <returns>归一后的过滤委托</returns>
    /// <exception cref="ArgumentNullException">后续过滤委托为空时抛出</exception>
    public static EndpointFilterDelegate Wrap(EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return async invocationContext =>
        {
            var result = await next(invocationContext).ConfigureAwait(false);
            var httpContext = invocationContext.HttpContext;
            if (httpContext.Response is
                { StatusCode: StatusCodes.Status400BadRequest, ContentType: null, HasStarted: false })
            {
                await FurionProblemResponse.WriteBindingFailureAsync(httpContext).ConfigureAwait(false);
                return Results.Empty;
            }

            return WrapResult(result);
        };
    }

    /// <summary>
    /// 归一处理器结果
    /// </summary>
    /// <param name="result">处理器返回值</param>
    /// <returns>归一后的响应结果</returns>
    public static object? WrapResult(object? result)
    {
        return result switch
        {
            null => Results.StatusCode(StatusCodes.Status204NoContent),
            IResult => result,
            string text => Results.Text(text, "text/plain; charset=utf-8"),
            Stream stream => Results.Stream(stream),
            byte[] bytes => Results.Bytes(bytes),
            _ => new FurionTypedJsonResult(result, result.GetType())
        };
    }

    /// <summary>
    /// 按运行时类型写 JSON 的响应
    /// </summary>
    /// <remarks>
    /// 接口返回值按运行时类型序列化，派生属性不会丢。
    /// 序列化按宿主的 JSON 选项配置。
    /// </remarks>
    /// <param name="value">响应值</param>
    /// <param name="type">运行时类型</param>
    private sealed class FurionTypedJsonResult(object value, Type type) : IResult
    {
        /// <inheritdoc />
        /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
        public Task ExecuteAsync(HttpContext httpContext)
        {
            ArgumentNullException.ThrowIfNull(httpContext);
            return httpContext.Response.WriteAsJsonAsync(value, type, options: null, contentType: null,
                cancellationToken: httpContext.RequestAborted);
        }
    }
}
