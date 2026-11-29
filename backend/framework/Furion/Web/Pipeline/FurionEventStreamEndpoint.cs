// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http.Metadata;

namespace Furion.Web.Pipeline;

/// <summary>
/// 端点事件流声明识别
/// </summary>
/// <remarks>
/// 只看端点元数据，不读取请求头，也不判断响应是否已开始写出。
/// </remarks>
internal static class FurionEventStreamEndpoint
{
    /// <summary>
    /// 判断端点是否声明 SSE 产出
    /// </summary>
    /// <param name="endpoint">请求命中的端点</param>
    /// <returns>声明 SSE 产出时返回真</returns>
    /// <exception cref="ArgumentNullException">端点为空时抛出</exception>
    internal static bool DeclaresEventStream(Endpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        foreach (var produces in endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>())
        {
            foreach (var contentType in produces.ContentTypes)
            {
                if (!string.IsNullOrEmpty(contentType)
                    && contentType.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
