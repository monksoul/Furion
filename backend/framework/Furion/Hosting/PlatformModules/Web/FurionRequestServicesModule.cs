// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Registry;
using Furion.Web.Endpoints;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 让插件在请求里解析到框架运行期注册的服务
/// </summary>
/// <remarks>
/// 创建的服务实例随请求结束释放。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionRequestServicesModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.TryAddSingleton<FurionHostRequestActivity>();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var requestActivity = app.ApplicationServices.GetRequiredService<FurionHostRequestActivity>();
        var runtimeRegistry = app.ApplicationServices.GetRequiredService<FurionDynamicServiceRegistry>();
        var administrationBoundary = app.ApplicationServices.GetService<FurionPluginAdministrationBoundary>();
        var pipelineTable = app.ApplicationServices.GetService<FurionPluginPipelineTable>();
        var options = app.ApplicationServices.GetService<FurionOptions>();
        app.Use(async (httpContext, inner) =>
        {
            await requestActivity.EnterAsync(httpContext.RequestAborted);
            requestActivity.BeginRequest();
            try
            {
                if (!IsPluginRequest(httpContext, pipelineTable, options))
                {
                    await inner(httpContext);
                    return;
                }

                var provider = new FurionRequestServiceProvider(
                    httpContext.RequestServices,
                    runtimeRegistry,
                    isProtectedAdministrationContract: administrationBoundary is null ? null : administrationBoundary.IsProtectedFor);
                httpContext.RequestServices = provider;
                httpContext.Response.RegisterForDisposeAsync(provider);
                await inner(httpContext);
            }
            finally
            {
                requestActivity.Exit();
            }
        });
    }

    /// <summary>
    /// 判断请求是否命中插件端点或插件前缀
    /// </summary>
    /// <remarks>
    /// 宿主端点仍使用宿主请求服务。
    /// </remarks>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="pipelineTable">插件中间件登记表，空时只按端点元数据判断</param>
    /// <param name="options">大脑配置，空时按默认路由前缀判断</param>
    /// <returns>插件请求返回真</returns>
    private static bool IsPluginRequest(HttpContext httpContext, FurionPluginPipelineTable? pipelineTable, FurionOptions? options)
    {
        var endpoint = httpContext.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not null)
        {
            return true;
        }

        if (pipelineTable is null)
        {
            return false;
        }

        var routePrefix = options?.RoutePrefix ?? FurionDefaults.RoutePrefix;
        if (httpContext.Request.Path.StartsWithSegments(routePrefix)
            || httpContext.Request.Path.StartsWithSegments(FurionDefaults.AuthenticationPath(routePrefix)))
        {
            return true;
        }

        return pipelineTable.TryResolve(httpContext.Request.Path, out var entry)
            && (entry.Prefix.Length > routePrefix.Length
                || entry.Prefix.Length == 0 && !FurionReservedPathPolicy.IsPlatformPath(httpContext.Request.Path, routePrefix));
    }
}

/// <summary>
/// 统计宿主处理中的请求，并控制缓存清理时机
/// </summary>
/// <remarks>
/// 请求进入时递增，离开时递减。
/// 清理缓存期间新请求等待。
/// </remarks>
internal sealed class FurionHostRequestActivity
{
    /// <summary>
    /// 同步对象
    /// </summary>
    private readonly object _gate = new();

    /// <summary>
    /// 处理中请求数
    /// </summary>
    private int _active;

    /// <summary>
    /// 是否正在清理缓存
    /// </summary>
    private bool _evicting;

    /// <summary>
    /// 当前异步流是否处于请求内
    /// </summary>
    private readonly AsyncLocal<bool> _inRequest = new();

    /// <summary>
    /// 等待缓存清理结束的信号，默认空
    /// </summary>
    private TaskCompletionSource? _evictionCompleted;

    /// <summary>
    /// 是否处于缓存清理期间
    /// </summary>
    internal bool IsEvicting
    {
        get
        {
            lock (_gate)
            {
                return _evicting;
            }
        }
    }

    /// <summary>
    /// 进入请求，清理缓存期间异步等待
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="OperationCanceledException">等待期间取消令牌触发时抛出</exception>
    internal async ValueTask EnterAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            Task wait;
            lock (_gate)
            {
                if (!_evicting)
                {
                    _active++;
                    return;
                }

                wait = (_evictionCompleted ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 标记当前异步流位于请求内
    /// </summary>
    internal void BeginRequest() => _inRequest.Value = true;

    /// <summary>
    /// 离开请求
    /// </summary>
    internal void Exit()
    {
        lock (_gate)
        {
            _inRequest.Value = false;
            if (_active > 0)
            {
                _active--;
            }

            if (_active == 0)
            {
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>
    /// 在请求排空后独占执行缓存清理
    /// </summary>
    /// <remarks>
    /// 等待上限 5 秒。
    /// 请求内发起时只等待其他请求退出，不等待当前请求自身。
    /// </remarks>
    /// <param name="action">缓存清理操作</param>
    /// <returns>执行了缓存清理返回真，等待超时返回假</returns>
    internal bool RunExclusive(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var inRequest = _inRequest.Value;
        var remainingActiveRequests = inRequest ? 1 : 0;
        var entered = false;
        TaskCompletionSource? evictionCompleted;
        lock (_gate)
        {
            _evicting = true;
            evictionCompleted = _evictionCompleted ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var deadline = Environment.TickCount64 + 5000;
            while (_active > remainingActiveRequests)
            {
                var remaining = (int)Math.Max(0, deadline - Environment.TickCount64);
                if (remaining == 0 || !Monitor.Wait(_gate, remaining))
                {
                    break;
                }
            }

            entered = _active == remainingActiveRequests;
        }

        try
        {
            if (entered)
            {
                action();
            }

            return entered;
        }
        finally
        {
            lock (_gate)
            {
                _evicting = false;
                evictionCompleted = _evictionCompleted;
                _evictionCompleted = null;
                Monitor.PulseAll(_gate);
            }

            evictionCompleted?.TrySetResult();
        }
    }
}
