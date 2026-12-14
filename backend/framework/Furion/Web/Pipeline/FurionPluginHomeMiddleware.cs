// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Endpoints;

namespace Furion.Web.Pipeline;

/// <summary>
/// 把插件根地址落到清单声明的默认入口
/// </summary>
/// <remarks>
/// 只处理普通插件槽根地址的 GET 与 HEAD 请求，命中时按清单声明重定向。
/// 落点在启用时已校验，解析不出来时回答 404 只作兜底并记错误日志。
/// 清单声明的前端入口不是默认文件名时，根地址 301 到该入口。
/// </remarks>
internal sealed class FurionPluginHomeMiddleware
{
    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 插件查询面
    /// </summary>
    private readonly IFurionPluginQuery _query;

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 根路由数据源快照
    /// </summary>
    private readonly FurionRootRouteTable _table;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginHomeMiddleware> _logger;

    /// <summary>
    /// 初始化插件根地址中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="query">插件查询面</param>
    /// <param name="options">大脑配置</param>
    /// <param name="table">根路由数据源快照</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">任一依赖为空时抛出</exception>
    public FurionPluginHomeMiddleware(RequestDelegate next, IFurionPluginQuery query, FurionOptions options,
        FurionRootRouteTable table, ILogger<FurionPluginHomeMiddleware> logger)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(logger);

        _next = next;
        _query = query;
        _options = options;
        _table = table;
        _logger = logger;
    }

    /// <summary>
    /// 处理请求
    /// </summary>
    /// <param name="context">请求上下文</param>
    /// <returns>处理任务</returns>
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Response.HasStarted
            || (HttpMethods.IsGet(context.Request.Method) is false
                && HttpMethods.IsHead(context.Request.Method) is false)
            || !TryGetPluginId(context.Request.Path.Value, _options.RoutePrefix, out var pluginId))
        {
            return _next(context);
        }

        var record = _query.Find(pluginId);
        if (record is null
            || !_query.IsActive(pluginId))
        {
            return _next(context);
        }

        if (!string.IsNullOrWhiteSpace(record.Manifest.Home))
        {
            if (FurionPluginHomeResolver.TryResolve(record, _options.RoutePrefix, _table, out var target))
            {
                context.Response.Redirect(target);
                return Task.CompletedTask;
            }

            _logger.LogError(
                "Plugin {PluginId} declares home '{Home}' that does not resolve inside the plugin; the plugin root answers 404.",
                pluginId, record.Manifest.Home);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        if (record.Manifest.Frontend is { Entry: { Length: > 0 } entry } && !IsDefaultDocumentName(entry))
        {
            var prefixBody = record.Manifest.GetPublicPrefixBody(_options.RoutePrefix);
            context.Response.Redirect("/" + prefixBody + "/" + entry.TrimStart('/'), permanent: true);
            return Task.CompletedTask;
        }

        return _next(context);
    }

    /// <summary>
    /// 判断入口是否为默认文件名
    /// </summary>
    /// <param name="entry">清单声明的入口文件</param>
    /// <returns>入口是默认文件名时返回真</returns>
    private static bool IsDefaultDocumentName(string entry)
    {
        var name = entry.Replace('\\', '/');
        var slash = name.LastIndexOf('/');
        name = slash < 0 ? name : name[(slash + 1)..];
        return string.Equals(name, "index.html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "index.htm", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 从请求路径取出插件标识
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="pluginId">取到的插件标识，未命中时为空</param>
    /// <returns>请求正好指向插件根地址时返回真</returns>
    private static bool TryGetPluginId(string? path, string routePrefix, out string pluginId)
    {
        pluginId = string.Empty;
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var prefix = routePrefix.TrimEnd('/');
        if (!path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = path[(prefix.Length + 1)..];
        var slash = rest.IndexOf('/');
        var identifier = slash < 0 ? rest : rest[..slash];
        var tail = slash < 0 ? string.Empty : rest[(slash + 1)..];
        if (identifier.Length == 0 || tail.Length > 0)
        {
            return false;
        }

        pluginId = identifier;
        return true;
    }
}
