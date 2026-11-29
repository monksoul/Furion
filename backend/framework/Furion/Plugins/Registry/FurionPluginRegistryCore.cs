// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心核心依赖
/// </summary>
/// <param name="Store">插件记录存储</param>
/// <param name="Storage">插件文件存储</param>
/// <param name="Host">插件装载宿主</param>
/// <param name="EventBus">事件总线</param>
/// <param name="Environment">宿主环境</param>
/// <param name="Options">宿主选项</param>
/// <param name="Ledger">待重启与待清理台账</param>
/// <param name="Logger">日志记录器</param>
/// <param name="TimeProvider">时钟，空时使用系统时钟</param>
/// <param name="Reclaimer">文件回收器，空时创建默认实现</param>
internal sealed record FurionPluginRegistryCore(
    IFurionPluginStore Store,
    IFurionPluginStorage Storage,
    IFurionPluginHost Host,
    FurionEventBus EventBus,
    IHostEnvironment Environment,
    FurionOptions Options,
    FurionPendingLedger Ledger,
    ILogger<FurionPluginRegistry> Logger,
    TimeProvider? TimeProvider,
    FurionPluginReclaimer? Reclaimer);
