// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 框架内置的默认值常量
/// </summary>
/// <remarks>
/// 本分部定义运行时上限、时限与规模常量。
/// </remarks>
public static partial class FurionDefaults
{
    /// <summary>
    /// 插件看门狗启动阶段名
    /// </summary>
    public const string WatchdogStartupPhase = "startup";

    /// <summary>
    /// 插件看门狗停止阶段名
    /// </summary>
    public const string WatchdogShutdownPhase = "shutdown";

    /// <summary>
    /// 插件看门狗释放阶段名
    /// </summary>
    public const string WatchdogDisposePhase = "dispose";

    /// <summary>
    /// 插件看门狗事件处理阶段名
    /// </summary>
    public const string WatchdogEventPhase = "event";

    /// <summary>
    /// 插件看门狗调用阶段名
    /// </summary>
    public const string WatchdogInvocationPhase = "invocation";

    /// <summary>
    /// 插件看门狗 hub 调用阶段名
    /// </summary>
    /// <remarks>
    /// 插件 hub 方法每次调用的限时阶段名。
    /// </remarks>
    public const string WatchdogHubPhase = "hub";

    /// <summary>
    /// 插件看门狗模块装配阶段名
    /// </summary>
    /// <remarks>
    /// 模块构造与两期装配回调的限时阶段名。
    /// </remarks>
    public const string WatchdogModulePhase = "module";

    /// <summary>
    /// 插件看门狗激活阶段名
    /// </summary>
    /// <remarks>
    /// 服务构造与能力工厂激活的归因阶段名。
    /// </remarks>
    public const string WatchdogActivationPhase = "activation";

    /// <summary>
    /// 插件看门狗健康检查阶段名
    /// </summary>
    /// <remarks>
    /// 插件自检的阶段名，检查项挂死或抛错按健康检查限时放弃并记为不健康。
    /// </remarks>
    public const string WatchdogHealthPhase = "health";

    /// <summary>
    /// 事件处理器执行限时
    /// </summary>
    /// <remarks>
    /// 事件分发一律限时，处理器挂死绝不阻塞发布方与卸载事务。
    /// </remarks>
    public static readonly TimeSpan EventHandlerTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 自动发现观测配置节名
    /// </summary>
    public const string DiscoveryConfigurationSectionName = "Furion:Discovery";

    /// <summary>
    /// 看门狗观测配置节名
    /// </summary>
    public const string WatchdogConfigurationSectionName = "Furion:Watchdog";

    /// <summary>
    /// 自动发现观测单插件记录上限默认值
    /// </summary>
    /// <remarks>
    /// 环形缓冲，满则丢最旧。
    /// </remarks>
    internal static readonly int DiscoveryPerPluginRecordLimit = 1024;

    /// <summary>
    /// 自动发现观测全局记录上限默认值
    /// </summary>
    internal static readonly int DiscoveryGlobalRecordLimit = 8192;

    /// <summary>
    /// 自动发现观测单次查询返回上限默认值
    /// </summary>
    internal static readonly int DiscoveryQueryResultLimit = 512;

    /// <summary>
    /// 看门狗观测单插件记录上限默认值
    /// </summary>
    internal static readonly int WatchdogPerPluginRecordLimit = 1024;

    /// <summary>
    /// 看门狗观测全局记录上限默认值
    /// </summary>
    internal static readonly int WatchdogGlobalRecordLimit = 8192;

    /// <summary>
    /// 看门狗观测单次查询返回上限默认值
    /// </summary>
    internal static readonly int WatchdogQueryResultLimit = 512;

    /// <summary>
    /// 看门狗执行中守卫登记上限默认值
    /// </summary>
    internal static readonly int WatchdogActiveGuardLimit = 4096;

    /// <summary>
    /// 事件总线配置节名
    /// </summary>
    /// <remarks>
    /// 分区执行深度上界配在本节之下。
    /// </remarks>
    public const string EventsConfigurationSectionName = "Furion:Events";
}
