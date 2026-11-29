// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Web.Endpoints;

namespace Furion.Web.Pipeline;

/// <summary>
/// 把插件边界抛出的异常写成统一问题响应
/// </summary>
/// <remarks>
/// 插件业务异常按自身错误码写出，其余归为 <c>plugin.unhandled_exception</c>。
/// 宿主自身的异常原样向上抛出。
/// 响应已开始写出时不改写响应。
/// </remarks>
internal sealed class FurionPluginExceptionBoundaryMiddleware
{
    /// <summary>
    /// 未处理异常的问题详情文案
    /// </summary>
    /// <remarks>
    /// 堆栈只进宿主日志，不进响应体。
    /// </remarks>
    private const string UnhandledExceptionDetail = "The plugin handler failed. Look up the trace id in the host log for details.";

    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 插件中间件前缀登记表
    /// </summary>
    private readonly FurionPluginPipelineTable? _table;

    /// <summary>
    /// 初始化插件异常边界中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="table">插件中间件前缀登记表，默认空表示从请求容器解析</param>
    /// <exception cref="ArgumentNullException">后续请求委托为空时抛出</exception>
    public FurionPluginExceptionBoundaryMiddleware(RequestDelegate next, FurionPluginPipelineTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        _next = next;
        _table = table;
    }

    /// <summary>
    /// 执行后续管道并归一插件异常
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    /// <exception cref="FurionException">宿主请求或响应已开始写出时原样抛出</exception>
    /// <exception cref="OperationCanceledException">请求取消时原样抛出</exception>
    /// <exception cref="Exception">其他宿主请求异常，或响应已开始写出时原样抛出</exception>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            await _next(context);
        }
        catch (FurionException exception) when (!context.Response.HasStarted)
        {
            var pluginId = ResolvePluginId(context);
            if (pluginId is null)
            {
                throw;
            }

            await FurionProblemResponse.WriteExceptionAsync(context, exception, pluginId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && !context.Response.HasStarted)
        {
            var pluginId = ResolvePluginId(context);
            if (pluginId is null)
            {
                throw;
            }

            var logger = context.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.ForPlugin(pluginId));
            logger?.LogError(
                exception,
                "Plugin {PluginId} {Method} {Path} threw an unhandled exception. ErrorCode={ErrorCode}.",
                pluginId,
                context.Request.Method,
                context.Request.Path.Value,
                FurionDefaults.PluginUnhandledExceptionCode);
            await FurionProblemResponse.WriteAsync(
                context,
                StatusCodes.Status500InternalServerError,
                FurionDefaults.PluginUnhandledExceptionCode,
                "Internal Server Error",
                UnhandledExceptionDetail,
                pluginId,
                context.Request.Path);
        }
    }

    /// <summary>
    /// 解析本次请求的归属插件标识
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>插件标识，宿主请求为空</returns>
    private string? ResolvePluginId(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { PluginId.Length: > 0 } metadata)
        {
            return metadata.PluginId;
        }

        var table = _table ?? context.RequestServices?.GetService<FurionPluginPipelineTable>();
        return table is not null && FurionPluginPipelineMatcher.TryResolve(context, table, out var entry)
            ? entry.PluginId
            : null;
    }
}
