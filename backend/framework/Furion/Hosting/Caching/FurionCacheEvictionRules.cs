// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;
using System.Runtime.Versioning;

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存驱逐规则表
/// </summary>
/// <remarks>
/// 规则在运行时版本区间外或依赖目标取不到时自动停用。
/// 停用的锚点不清理，程序集可能保留到进程重启。
/// 每条规则可以单独关闭，关闭不抛错，只计入跳过数并写日志。
/// </remarks>
internal static class FurionCacheEvictionRules
{
    /// <summary>
    /// 规则表版本，规则或版本区间变更时递增
    /// </summary>
    /// <remarks>
    /// 只供观测与排障，不参与判定。
    /// </remarks>
    public const int RuleSetVersion = 15;

    /// <summary>
    /// 规则判为可执行的原因
    /// </summary>
    public const string AppliedReason = "applied";

    /// <summary>
    /// 规则因运行时版本不在区间内被停用的原因
    /// </summary>
    public const string RuntimeOutOfRangeReason = "runtime_out_of_range";

    /// <summary>
    /// 规则因依赖目标取不到被停用的原因
    /// </summary>
    public const string TargetMissingReason = "target_missing";

    /// <summary>
    /// 规则因配置显式关闭的原因
    /// </summary>
    public const string DisabledByConfigurationReason = "disabled_by_configuration";

    /// <summary>
    /// 依赖注入构造函数缓存规则名
    /// </summary>
    public const string ActivatorUtilities = "activator-utilities";

    /// <summary>
    /// 数据注解缓存驱逐规则名
    /// </summary>
    public const string DataAnnotations = "data-annotations";

    /// <summary>
    /// EF Core 服务提供器缓存规则名
    /// </summary>
    public const string EntityFramework = "entity-framework";

    /// <summary>
    /// Json.NET 元数据缓存规则名
    /// </summary>
    public const string JsonNet = "jsonnet";

    /// <summary>
    /// JSON 元数据缓存规则名
    /// </summary>
    public const string Json = "json";

    /// <summary>
    /// 宿主静态事件与静态回调规则名
    /// </summary>
    public const string StaticCallbacks = "static-callbacks";

    /// <summary>
    /// 运行时事件监听器静态表规则名
    /// </summary>
    public const string EventListeners = "event-listeners";

    /// <summary>
    /// 运行时诊断监听器静态表规则名
    /// </summary>
    public const string DiagnosticsListeners = "diagnostics-listeners";

    /// <summary>
    /// 第三方库静态缓存通用清扫规则名
    /// </summary>
    public const string StaticSweep = "static-sweep";

    /// <summary>
    /// 指标仪表缓存规则名
    /// </summary>
    public const string Metrics = "metrics";

    /// <summary>
    /// MVC 类型缓存驱逐规则名
    /// </summary>
    public const string Mvc = "mvc";

    /// <summary>
    /// 宿主单例实例缓存驱逐规则名
    /// </summary>
    public const string HostCaches = "host-caches";

    /// <summary>
    /// 宿主内存缓存驱逐规则名
    /// </summary>
    public const string MemoryCache = "memory-cache";

    /// <summary>
    /// 数组池缓存驱逐规则名
    /// </summary>
    public const string ArrayPools = "array-pools";

    /// <summary>
    /// 接口描述缓存驱逐规则名
    /// </summary>
    public const string ApiExplorer = "api-explorer";

    /// <summary>
    /// 进程级跟踪监听器集合驱逐规则名
    /// </summary>
    public const string TraceListeners = "trace-listeners";

    /// <summary>
    /// 进程级应用数据槽驱逐规则名
    /// </summary>
    public const string AppContextData = "app-context-data";

    /// <summary>
    /// 规则经过验证的运行时区间
    /// </summary>
    /// <remarks>
    /// 越界时规则整体停用，启动期审计器汇总告警一次。
    /// </remarks>
    public static FurionCacheEvictionRuntimeRange RuntimeRange { get; } = ResolveRuntimeRange();

    /// <summary>
    /// 全部规则
    /// </summary>
    public static IReadOnlyList<FurionCacheEvictionRule> All { get; } =
    [
        new(ActivatorUtilities, typeof(FurionActivatorUtilitiesCacheAnchor), [FurionCacheAnchorTargets.ActivatorUtilities], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(DataAnnotations, typeof(FurionDataAnnotationsCacheAnchor), [FurionCacheAnchorTargets.ValidationAttributeStore], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(EntityFramework, typeof(FurionEntityFrameworkCacheAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(JsonNet, typeof(FurionJsonNetCacheAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(StaticCallbacks, typeof(FurionStaticCallbackAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(EventListeners, typeof(FurionEventListenerCacheAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(DiagnosticsListeners, typeof(FurionDiagnosticsListenerCacheAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(StaticSweep, typeof(FurionStaticCacheSweepAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(Json, typeof(FurionJsonCacheAnchor), [FurionCacheAnchorTargets.MvcOptions, FurionCacheAnchorTargets.MvcJsonOptions, FurionCacheAnchorTargets.HttpJsonOptions, FurionCacheAnchorTargets.ReflectionEmitCachingMemberAccessor, FurionCacheAnchorTargets.DefaultJsonTypeInfoResolver], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(Metrics, typeof(FurionMetricsCacheAnchor), [FurionCacheAnchorTargets.Metrics], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(Mvc, typeof(FurionMvcCacheAnchor), [FurionCacheAnchorTargets.ParameterBindingMethodCache, FurionCacheAnchorTargets.CachedExpressionCompiler, FurionCacheAnchorTargets.ClientValidatorCache, FurionCacheAnchorTargets.ValidatorCache, FurionCacheAnchorTargets.TypeActivatorCache, FurionCacheAnchorTargets.TypeDescriptor, FurionCacheAnchorTargets.PropertyHelper], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(ApiExplorer, typeof(FurionApiExplorerCacheAnchor), [FurionCacheAnchorTargets.ApiDescriptionGroupCollectionProvider], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(HostCaches, typeof(FurionHostCacheAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(MemoryCache, typeof(FurionMemoryCacheAnchor), [FurionCacheAnchorTargets.MemoryCache], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(ArrayPools, typeof(FurionArrayPoolCacheAnchor), [FurionCacheAnchorTargets.ArrayPool], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(TraceListeners, typeof(FurionTraceListenerCacheAnchor), [], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion),
        new(AppContextData, typeof(FurionAppContextDataCacheAnchor), [FurionCacheAnchorTargets.AppContext], RuntimeRange.MinimumVersion, RuntimeRange.MaximumVersion)
    ];

    /// <summary>
    /// 判定全部规则本次是否执行
    /// </summary>
    /// <param name="runtimeVersion">当前运行时版本</param>
    /// <param name="targetExists">目标类型是否可解析</param>
    /// <param name="disabledNames">配置里关闭的规则名，空表示没有关闭</param>
    /// <returns>按规则表顺序排列的判定结果</returns>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public static IReadOnlyList<FurionCacheEvictionRuleStatus> Evaluate(Version runtimeVersion, Func<string, bool> targetExists, IReadOnlyCollection<string> disabledNames)
    {
        ArgumentNullException.ThrowIfNull(runtimeVersion);
        ArgumentNullException.ThrowIfNull(targetExists);
        ArgumentNullException.ThrowIfNull(disabledNames);

        var statuses = new List<FurionCacheEvictionRuleStatus>(All.Count);
        foreach (var rule in All)
        {
            if (Contains(disabledNames, rule.Name))
            {
                statuses.Add(new FurionCacheEvictionRuleStatus(rule.Name, rule.AnchorType, false, DisabledByConfigurationReason));
                continue;
            }

            if (runtimeVersion < rule.MinimumVersion || runtimeVersion >= rule.MaximumVersion)
            {
                statuses.Add(new FurionCacheEvictionRuleStatus(rule.Name, rule.AnchorType, false, RuntimeOutOfRangeReason));
                continue;
            }

            var missing = rule.Targets.FirstOrDefault(target => !targetExists(target));
            statuses.Add(missing is null
                ? new FurionCacheEvictionRuleStatus(rule.Name, rule.AnchorType, true, AppliedReason)
                : new FurionCacheEvictionRuleStatus(rule.Name, rule.AnchorType, false, TargetMissingReason + ":" + missing));
        }

        return statuses;
    }

    /// <summary>
    /// 从构建目标框架标注解析运行时区间
    /// </summary>
    /// <remarks>
    /// 读不到目标框架标注时退回当前运行时主版本。
    /// </remarks>
    /// <returns>左闭右开的运行时区间</returns>
    /// <exception cref="InvalidOperationException">构建目标框架标注无法解析时抛出</exception>
    private static FurionCacheEvictionRuntimeRange ResolveRuntimeRange()
    {
        const string versionMarker = "Version=v";
        var frameworkName = typeof(FurionCacheEvictionRules).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        var markerIndex = frameworkName?.IndexOf(versionMarker, StringComparison.Ordinal) ?? -1;
        if (markerIndex < 0)
        {
            var currentMajor = Environment.Version.Major;
            return new FurionCacheEvictionRuntimeRange(new Version(currentMajor, 0), new Version(currentMajor + 1, 0));
        }

        if (!Version.TryParse(frameworkName![(markerIndex + versionMarker.Length)..], out var target) || target.Major < 1)
        {
            throw new InvalidOperationException($"The rule set was built for an unreadable target framework '{frameworkName}'; cache eviction rules cannot name their verified runtime range.");
        }

        return new FurionCacheEvictionRuntimeRange(new Version(target.Major, target.Minor), new Version(target.Major + 1, target.Minor));
    }

    /// <summary>
    /// 判断关闭名单里是否有指定规则名
    /// </summary>
    /// <param name="disabledNames">关闭的规则名</param>
    /// <param name="name">规则名</param>
    /// <returns>命中时返回真</returns>
    private static bool Contains(IReadOnlyCollection<string> disabledNames, string name)
    {
        foreach (var candidate in disabledNames)
        {
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
