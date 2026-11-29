// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Endpoints;

/// <summary>
/// 插件端点声明了非法的调用限时元数据
/// </summary>
/// <remarks>
/// 端点登记时抛出，稳定错误码为 <c>plugin.endpoint.invalid_request</c>。
/// </remarks>
/// <param name="message">异常消息</param>
internal sealed class FurionPluginEndpointTimeoutException(string message) : FurionException(FurionDefaults.PluginEndpointInvalidRequestCode, message);
