// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Runtime;

namespace Furion.Plugins.Scope;

/// <summary>
/// 插件启动与停止时拿到的运行时上下文
/// </summary>
/// <remarks>
/// 服务、端点与中间件在 <see cref="IFurionModule"/> 中注册。
/// </remarks>
public interface IFurionPluginContext
{
    /// <summary>
    /// 本插件的标识
    /// </summary>
    string PluginId { get; }

    /// <summary>
    /// 本插件的清单
    /// </summary>
    FurionPluginManifest Manifest { get; }

    /// <summary>
    /// 本插件的环境
    /// </summary>
    IFurionPluginEnvironment Environment { get; }

    /// <summary>
    /// 服务提供器
    /// </summary>
    /// <remarks>
    /// 解析其他服务，写法与原生依赖注入相同。
    /// </remarks>
    IServiceProvider Services { get; }

    /// <summary>
    /// 日志记录器
    /// </summary>
    ILogger Logger { get; }

    /// <summary>
    /// 事件总线
    /// </summary>
    /// <remarks>
    /// 在本上下文订阅的事件归属本插件，卸载或禁用时自动取消。
    /// </remarks>
    IFurionEventBus EventBus { get; }

    /// <summary>
    /// 可释放资源登记处
    /// </summary>
    /// <remarks>
    /// 登记需要手动释放的对象，插件停用或卸载时大脑统一释放，单个失败不影响其他对象。
    /// </remarks>
    IFurionPluginResourceLedger Resources { get; }
}
