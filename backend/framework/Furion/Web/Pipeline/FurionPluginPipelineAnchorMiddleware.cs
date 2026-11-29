// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Web.Endpoints;

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件中间件锚点
/// </summary>
/// <remarks>
/// 按请求路径前缀运行插件注册的中间件，位置在路由之后、终端之前。
/// 根槽空前缀不遮蔽平台端点，已命中插件端点时按插件相对路径运行且不额外限时。
/// 其余请求有插件调用限时，超时回 504 或断开连接。
/// </remarks>
internal sealed class FurionPluginPipelineAnchorMiddleware
{
    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 插件中间件前缀登记表
    /// </summary>
    private readonly FurionPluginPipelineTable _table;

    /// <summary>
    /// 单次调用限时
    /// </summary>
    private readonly TimeSpan _timeout;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 初始化插件中间件锚点
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="table">插件中间件前缀登记表</param>
    /// <param name="options">大脑配置</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionPluginPipelineAnchorMiddleware(RequestDelegate next, FurionPluginPipelineTable table,
        FurionOptions options, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _next = next;
        _table = table;
        _timeout = options.PluginCall.InvocationTimeout;
        _routePrefix = options.RoutePrefix;
        _logger = loggerFactory.CreateLogger(FurionLogCategories.Watchdog);
    }

    /// <summary>
    /// 按前缀运行插件中间件并续行
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!FurionPluginPipelineMatcher.TryResolve(context, _table, out var entry) ||
            (entry.Prefix.Length == 0 &&
             FurionReservedPathPolicy.IsPlatformPath(context.Request.Path, _routePrefix)))
        {
            return _next(context);
        }

        var endpoint = context.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();

        var branch = entry.GetBranch(_next);
        if (metadata is not null)
        {
            return RunInPrefixAsync(context, entry.Prefix, branch);
        }

        var timeProvider = context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
        return FurionPluginWatchdog.GuardHttpRequestAsync(context,
            () => RunInPrefixAsync(context, entry.Prefix, branch), _timeout, entry.PluginId, _logger, timeProvider);
    }

    /// <summary>
    /// 按插件前缀裁剪请求路径后运行插件分支
    /// </summary>
    /// <remarks>
    /// 所有插件请求都裁掉插件前缀，插件中间件与端点看到相对本插件的路径。
    /// 根前端槽前缀为空串。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="prefix">插件公开前缀，带前导斜杠</param>
    /// <param name="branch">插件请求分支</param>
    private static async Task RunInPrefixAsync(HttpContext context, string prefix, RequestDelegate branch)
    {
        if (prefix.Length == 0)
        {
            await branch(context);
            return;
        }

        var originalPath = context.Request.Path;
        if (originalPath.StartsWithSegments(new PathString(prefix), out var remaining))
        {
            context.Request.Path = remaining;
        }

        try
        {
            await branch(context);
        }
        finally
        {
            context.Request.Path = originalPath;
        }
    }
}
