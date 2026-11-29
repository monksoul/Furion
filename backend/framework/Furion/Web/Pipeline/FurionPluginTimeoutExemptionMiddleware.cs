// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.SignalR;

namespace Furion.Web.Pipeline;

/// <summary>
/// 原生请求限时豁免中间件
/// </summary>
/// <remarks>
/// hub、SSE 端点与声明禁用限时的端点不受原生请求限时约束。
/// </remarks>
/// <param name="next">后续请求委托</param>
internal sealed class FurionPluginTimeoutExemptionMiddleware(RequestDelegate next)
{
    /// <summary>
    /// 按端点元数据关闭原生请求限时
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var endpoint = context.GetEndpoint();
        if (endpoint is not null
            && (endpoint.Metadata.GetMetadata<FurionPluginInvocationMetadataAttribute>()?.DisableTimeout == true
                || endpoint.Metadata.GetMetadata<HubMetadata>() is not null
                || FurionEventStreamEndpoint.DeclaresEventStream(endpoint)))
        {
            context.Features.Get<IHttpRequestTimeoutFeature>()?.DisableTimeout();
        }

        await next(context).ConfigureAwait(false);
    }
}
