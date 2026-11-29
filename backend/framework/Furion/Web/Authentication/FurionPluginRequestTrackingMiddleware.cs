// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;

namespace Furion.Web.Authentication;

/// <summary>
/// 登记和跟踪插件端点上正在执行的请求
/// </summary>
/// <remarks>
/// 插件卸载或禁用时立即取消这个插件的全部在飞请求并断开连接。
/// 插件被禁用后，发往这个插件的请求直接返回 404。
/// 浏览器跨域预检请求不登记，端点自己声明 OPTIONS 的除外。
/// </remarks>
internal sealed class FurionPluginRequestTrackingMiddleware
{
    /// <summary>
    /// 请求登记序号在请求项里的键
    /// </summary>
    internal const string RequestIdentityItemKey = "Furion.PluginRequestIdentity.Id";

    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 初始化在飞请求登记中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <exception cref="ArgumentNullException">后续请求委托为空时抛出</exception>
    public FurionPluginRequestTrackingMiddleware(RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(next);
        _next = next;
    }

    /// <summary>
    /// 登记在飞请求并续行
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="requests">在飞请求跟踪器，默认空时跳过登记</param>
    /// <param name="pipelines">插件前缀管道表，默认空表示不按前缀识别无端点请求</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    public async Task InvokeAsync(HttpContext context, FurionPluginRequestTracker? requests = null,
        FurionPluginPipelineTable? pipelines = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var endpoint = context.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
        var pluginId = metadata?.PluginId;

        if (pluginId is null && pipelines is not null &&
            FurionPluginPipelineMatcher.TryResolve(context, pipelines, out var pipelineEntry))
        {
            pluginId = pipelineEntry.PluginId;
        }

        if (pluginId is null ||
            (HttpMethods.IsOptions(context.Request.Method) &&
             context.Request.Headers.ContainsKey(HeaderNames.AccessControlRequestMethod) &&
             (endpoint is null || !DeclaresOptions(endpoint))) ||
            requests is null)
        {
            await _next(context);
            return;
        }

        var handle = requests.Register(pluginId, context);
        if (handle.Cancellation.IsCancellationRequested)
        {
            requests.Release(pluginId, handle);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Items[RequestIdentityItemKey] = handle.Id;
        var originalAborted = context.RequestAborted;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(originalAborted, handle.Cancellation.Token);
        context.RequestAborted = linked.Token;
        await using var abortRegistration =
            handle.Cancellation.Token.Register(static state => ((HttpContext)state!).Abort(), context);
        try
        {
            await _next(context);
        }
        finally
        {
            context.Items.Remove(RequestIdentityItemKey);
            context.RequestAborted = originalAborted;
            requests.Release(pluginId, handle);
        }
    }

    /// <summary>
    /// 判断端点是否声明 OPTIONS 方法
    /// </summary>
    /// <param name="endpoint">目标端点</param>
    /// <returns>是否声明 OPTIONS</returns>
    private static bool DeclaresOptions(Endpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        return methods is not null && methods.Any(static method =>
            string.Equals(method, HttpMethods.Options, StringComparison.OrdinalIgnoreCase));
    }
}
