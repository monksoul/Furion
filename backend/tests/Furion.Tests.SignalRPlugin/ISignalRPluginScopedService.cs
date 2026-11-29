// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// SignalR 探针插件按请求作用域服务
/// </summary>
/// <remarks>
/// 每次 hub 调用解析一个实例，同一次调用内多次解析得到同一个。
/// 用来确认插件注册的作用域服务在 hub 里可用。
/// </remarks>
public interface ISignalRPluginScopedService
{
    /// <summary>
    /// 插件标识标记
    /// </summary>
    string Marker { get; }

    /// <summary>
    /// 本次作用域实例标识
    /// </summary>
    string InstanceId { get; }
}
