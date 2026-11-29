// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.PagesPlugin2;

/// <summary>
/// 页面验收插件按请求作用域服务
/// </summary>
/// <remarks>
/// 每个请求解析一个实例，同一个请求内多次解析得到同一个。
/// 用来确认插件注册的服务能注入页面模型。
/// </remarks>
public interface IPagesPluginScopedService
{
    /// <summary>
    /// 插件标识标记
    /// </summary>
    string Marker { get; }

    /// <summary>
    /// 本次请求的实例标识
    /// </summary>
    string InstanceId { get; }
}
