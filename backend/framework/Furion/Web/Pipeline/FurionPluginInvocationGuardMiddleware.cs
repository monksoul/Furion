// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.SignalR;

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件终端执行守卫中间件
/// </summary>
/// <remarks>
/// 带插件归属元数据的终端限时执行，超时未开始响应回写 504。
/// 宿主与大脑终端直接续行，hub 端点与流式终端不纳入限时。
/// 端点可用 <see cref="FurionPluginInvocationMetadataAttribute"/> 在上限内覆盖限时，不能关闭。
/// </remarks>
internal sealed class FurionPluginInvocationGuardMiddleware
{
    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 单次调用限时
    /// </summary>
    private readonly TimeSpan _timeout;

    /// <summary>
    /// 单次调用限时放大上限
    /// </summary>
    private readonly TimeSpan _maxTimeout;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 初始化插件终端执行守卫中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="options">大脑配置</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <exception cref="ArgumentNullException">后续委托、配置或日志工厂为空时抛出</exception>
    public FurionPluginInvocationGuardMiddleware(RequestDelegate next, FurionOptions options, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _next = next;
        _timeout = options.PluginCall.InvocationTimeout;
        _maxTimeout = FurionPluginInvocationTimeouts.Scale(_timeout, FurionPluginInvocationTimeouts.Multiplier);
        _logger = loggerFactory.CreateLogger(FurionLogCategories.Watchdog);
    }

    /// <summary>
    /// 对插件终端限时执行并续行
    /// </summary>
    /// <remarks>
    /// 插件抛出的业务异常在响应未开始时改写为统一问题详情，稳定错误码不丢失。
    /// 非业务异常照常抛出。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    /// <exception cref="FurionException">响应已开始或请求取消时业务异常向上抛出</exception>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var endpoint = context.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
        if (metadata is null)
        {
            await _next(context);
            return;
        }

        var invocation = endpoint!.Metadata.GetMetadata<FurionPluginInvocationMetadataAttribute>();
        if (endpoint.Metadata.GetMetadata<HubMetadata>() is not null
            || FurionEventStreamEndpoint.DeclaresEventStream(endpoint))
        {
            await _next(context);
            return;
        }

        var declared = invocation?.Timeout;
        var timeout = declared is { } candidate && candidate > TimeSpan.Zero && candidate <= _maxTimeout
            ? candidate
            : _timeout;
        var timeProvider = context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
        Func<Task> invoke = IsSynchronousControllerAction(endpoint)
            ? () => Task.Run(() => _next(context))
            : () => _next(context);
        try
        {
            await FurionPluginWatchdog.GuardHttpRequestAsync(context, invoke, timeout, metadata.PluginId, _logger, timeProvider);
        }
        catch (FurionException exception)
        {
            if (context.Response.HasStarted || context.RequestAborted.IsCancellationRequested)
            {
                throw;
            }

            await FurionProblemResponse.WriteExceptionAsync(context, exception, metadata.PluginId);
        }
    }

    /// <summary>
    /// 判断 MVC 动作是否为同步返回
    /// </summary>
    /// <param name="endpoint">请求命中的端点</param>
    /// <returns>动作方法不返回任务时返回真</returns>
    private static bool IsSynchronousControllerAction(Endpoint endpoint)
    {
        var descriptor = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
        return descriptor?.MethodInfo.ReturnType is { } returnType
            && !typeof(Task).IsAssignableFrom(returnType);
    }
}
