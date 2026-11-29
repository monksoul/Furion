// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace Furion.Web.Pipeline;

/// <summary>
/// 长连接请求识别
/// </summary>
/// <remarks>
/// 长连接指 SSE 流、SignalR 连接与 WebSocket 升级请求。
/// 只看端点元数据与连接特性，不读取客户端请求头。
/// </remarks>
internal static class FurionLongLivedRequest
{
    /// <summary>
    /// 判断请求是否长连接
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>是长连接请求时返回真</returns>
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    internal static bool IsLongLived(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Features.Get<IHttpWebSocketFeature>() is { IsWebSocketRequest: true })
        {
            return true;
        }

        var endpoint = context.GetEndpoint();
        return endpoint is not null
            && (endpoint.Metadata.GetMetadata<HubMetadata>() is not null || FurionEventStreamEndpoint.DeclaresEventStream(endpoint));
    }
}
