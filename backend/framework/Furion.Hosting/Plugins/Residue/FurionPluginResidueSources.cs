// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 内置残留持有源标识
/// </summary>
/// <remarks>
/// 诊断报告和日志用这些稳定标识指出引用来自框架运行时的哪个子系统。
/// 第三方宿主侧探针自定义标识时，不要与这些常量重名。
/// </remarks>
public static class FurionPluginResidueSources
{
    /// <summary>
    /// 事件订阅
    /// </summary>
    public const string EventSubscriptions = "event-subscriptions";

    /// <summary>
    /// 运行期注册的端点
    /// </summary>
    public const string Endpoints = "endpoints";

    /// <summary>
    /// 动态注册的服务
    /// </summary>
    public const string DynamicServices = "dynamic-services";

    /// <summary>
    /// 在途请求，已经开始但还没跑完的请求
    /// </summary>
    public const string InFlightRequests = "in-flight-requests";

    /// <summary>
    /// 健康检查
    /// </summary>
    public const string HealthChecks = "health-checks";

    /// <summary>
    /// 插件发现来源
    /// </summary>
    public const string DiscoverySources = "discovery-sources";

    /// <summary>
    /// 插件运行期登记
    /// </summary>
    public const string Runtime = "runtime";

    /// <summary>
    /// 进程级静态类型缓存
    /// </summary>
    public const string StaticCaches = "static-caches";

    /// <summary>
    /// MVC 接口描述缓存
    /// </summary>
    public const string ApiDescriptions = "api-descriptions";

    /// <summary>
    /// MVC 应用部件与动作描述符
    /// </summary>
    public const string ApplicationParts = "application-parts";

    /// <summary>
    /// 宿主认证面
    /// </summary>
    public const string Authentication = "authentication";

    /// <summary>
    /// 宿主单例上的实例缓存
    /// </summary>
    /// <remarks>
    /// 静态字段扫描覆盖不到的那一类缓存，例如挂在宿主单例对象上的并发字典。
    /// </remarks>
    public const string HostCaches = "host-caches";

    /// <summary>
    /// 数组池按元素类型保留的缓冲数组
    /// </summary>
    public const string ArrayPools = "array-pools";

    /// <summary>
    /// JSON 序列化选项里缓存的插件类型元数据
    /// </summary>
    public const string Json = "json";

    /// <summary>
    /// 宿主内存缓存里以插件类型或插件实例为键或值的条目
    /// </summary>
    public const string MemoryCache = "memory-cache";

    /// <summary>
    /// 运行时诊断监听器表与活动源监听器列表
    /// </summary>
    public const string DiagnosticsListeners = "diagnostics-listeners";

    /// <summary>
    /// 进程级静态事件与静态回调
    /// </summary>
    public const string StaticCallbacks = "static-callbacks";

    /// <summary>
    /// 运行时事件监听器静态表
    /// </summary>
    public const string EventListeners = "event-listeners";

    /// <summary>
    /// 指标仪表与观测回调
    /// </summary>
    public const string Metrics = "metrics";

    /// <summary>
    /// 装载上下文之外的不可回收程序集副本
    /// </summary>
    /// <remarks>
    /// 插件程序集被 <c>Assembly.LoadFile</c>、<c>Assembly.LoadFrom</c> 或默认上下文再装载一份时的持有源。
    /// </remarks>
    public const string NonCollectibleLoads = "non-collectible-loads";

    /// <summary>
    /// 插件目录里仍被进程映射的原生库
    /// </summary>
    /// <remarks>
    /// 原生库按路径映射，装载上下文回收后由框架释放。
    /// </remarks>
    public const string NativeLibraries = "native-libraries";

    /// <summary>
    /// 进程级跟踪监听器集合
    /// </summary>
    public const string TraceListeners = "trace-listeners";

    /// <summary>
    /// 进程级应用数据槽
    /// </summary>
    public const string AppContextData = "app-context-data";

    /// <summary>
    /// 由插件自身请求发起的停用
    /// </summary>
    /// <remarks>
    /// 插件承载管理面时，重载或升级请求由插件自己的端点执行，发起请求的栈帧钉住旧装载上下文。
    /// </remarks>
    public const string SelfInitiatedRetirement = "self-initiated-retirement";
}
