// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件端点调用契约
/// </summary>
/// <remarks>
/// 调用目标插件的公开端点，每个出站请求自动附带调用签名。
/// 用 <see cref="SendAsync"/> 发原始请求，用 <see cref="GetClient"/> 取地址基线就位的原生 <see cref="HttpClient"/>。
/// 反序列化由调用方自己做，契约不规定业务信封形状。
/// </remarks>
public interface IFurionPluginEndpointClient
{
    /// <summary>
    /// 发送原始请求
    /// </summary>
    /// <remarks>
    /// 默认缓冲响应内容后返回，流式或大体积响应传 <c>ResponseHeadersRead</c>。
    /// 缓冲模式下非 2xx 按问题详情消息抛 <see cref="FurionPluginCallException"/>，响应已由框架释放。
    /// 流式模式不判状态码，原始响应交回调用方，两种模式返回的响应都由调用方释放。
    /// </remarks>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="request">HTTP 请求</param>
    /// <param name="completionOption">响应读取方式，默认 <c>ResponseContentRead</c></param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>HTTP 响应</returns>
    /// <exception cref="ArgumentException">目标插件标识或请求地址非法时抛出</exception>
    /// <exception cref="ArgumentNullException">HTTP 请求为空时抛出</exception>
    /// <exception cref="FurionPluginCallException">调用自身、缓冲模式返回非 2xx 或响应体超限时抛出</exception>
    /// <exception cref="FurionPluginEndpointException">请求体超过配置上限时抛出</exception>
    Task<HttpResponseMessage> SendAsync(string targetPluginId, HttpRequestMessage request, HttpCompletionOption completionOption = HttpCompletionOption.ResponseContentRead, CancellationToken cancellationToken = default);

    /// <summary>
    /// 取得指向目标插件的命名客户端
    /// </summary>
    /// <remarks>
    /// 返回标准 <see cref="HttpClient"/>，地址基线已设为目标插件的公开前缀，签名头由框架补齐。
    /// 请求地址必须落在目标插件前缀内，越界与调用自身在发出前就失败。
    /// 非 2xx 与响应体超限都抛 <see cref="FurionPluginCallException"/>，客户端由调用方释放。
    /// </remarks>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <returns>指向目标插件的命名客户端</returns>
    /// <exception cref="ArgumentException">目标插件标识非法时抛出</exception>
    /// <exception cref="FurionPluginCallException">目标插件即调用方自身时抛出</exception>
    HttpClient GetClient(string targetPluginId);
}
