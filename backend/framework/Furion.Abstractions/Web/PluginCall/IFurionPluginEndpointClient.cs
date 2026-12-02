// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件端点调用契约
/// </summary>
/// <remarks>
/// 调用目标插件的公开端点，每个出站请求自动附带调用签名。
/// 用 <see cref="GetClient" /> 取地址基线就位的原生 <see cref="HttpClient" /> 发请求。
/// 反序列化由调用方自己做，契约不规定业务信封形状。
/// </remarks>
public interface IFurionPluginEndpointClient
{
    /// <summary>
    /// 取得指向目标插件的命名客户端
    /// </summary>
    /// <remarks>
    /// 返回标准 <see cref="HttpClient" />，地址基线已设为目标插件的公开前缀，签名头由框架补齐。
    /// 请求地址必须落在目标插件前缀内，越界与调用自身在发出前就失败。
    /// 非 2xx 与响应体超限都抛 <see cref="FurionPluginCallException" />，客户端由调用方释放。
    /// </remarks>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <returns>指向目标插件的命名客户端</returns>
    /// <exception cref="ArgumentNullException">目标插件标识为 null 时抛出</exception>
    /// <exception cref="ArgumentException">目标插件标识为空或只含空白，或不符合插件标识规则时抛出</exception>
    /// <exception cref="FurionPluginCallException">目标插件即调用方自身时抛出</exception>
    HttpClient GetClient(string targetPluginId);
}
