// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.OpenApiPlugin;

/// <summary>
/// 文档插件自有服务
/// </summary>
/// <remarks>
/// 验证插件注册的服务作为端点参数时不会被当作请求体。
/// </remarks>
public sealed class OpenApiProbeService
{
    /// <summary>
    /// 服务标记
    /// </summary>
    public string Value => "probe-service";
}
