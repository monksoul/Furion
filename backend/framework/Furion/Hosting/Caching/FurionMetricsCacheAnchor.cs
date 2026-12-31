// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Diagnostics.Metrics;

namespace Furion.Hosting.Caching;

/// <summary>
/// 释放插件装载上下文留下的指标仪表
/// </summary>
/// <remarks>
/// 仪表是进程级共享对象，释放会同时移除宿主与其他插件的观测回调。
/// 全部观测回调都来自被卸载的装载上下文时才释放，其余情况保留。
/// </remarks>
internal sealed class FurionMetricsCacheAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// 仪表内部观测集合字段的目标名
    /// </summary>
    private const string InstrumentsTargetName = "System.Diagnostics.Metrics.Meter._instruments";

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var disposed = 0;

        var metersField = typeof(Meter).GetField("s_allMeters", BindingFlags.Static | BindingFlags.NonPublic);
        if (metersField?.GetValue(null) is not IEnumerable<Meter> meters)
        {
            context.ReportMissingTarget("System.Diagnostics.Metrics.Meter.s_allMeters");
            return;
        }

        foreach (var meter in meters.ToArray())
        {
            var ownership = Classify(meter, context);
            if (ownership == MeterOwnership.None)
            {
                continue;
            }

            if (ownership == MeterOwnership.Shared)
            {
                context.ReportFailure(
                    $"meter '{meter.Name}' has both plugin callbacks and host or non-observable instruments; disposing it would break the host, so the plugin callback is left for the restart safety net");
                continue;
            }

            try
            {
                meter.Dispose();
                disposed++;
            }
            catch (Exception exception)
            {
                context.ReportFailure($"disposing meter '{meter.Name}' failed with {exception.GetType().Name}");
                logger?.LogWarning(exception, "Disposing a metrics meter of plugin {PluginId} failed; that meter may keep the assembly referenced until the process restarts.", context.PluginId);
            }
        }

        logger?.LogDebug("Disposed {Count} metrics meter or meters of plugin {PluginId}.", disposed, context.PluginId);
    }

    /// <summary>
    /// 判断仪表与观测回调是否只属于目标上下文
    /// </summary>
    /// <remarks>
    /// 全部仪器都有回调且回调都属于目标上下文时返回独占。
    /// 其他情况返回无归属或共享，仪表保留。
    /// 取不到观测集合字段时登记缺失目标，字段值为空按无仪器处理。
    /// </remarks>
    /// <param name="meter">指标仪表</param>
    /// <param name="context">插件缓存失效上下文</param>
    /// <returns>仪表归属分类</returns>
    private static MeterOwnership Classify(Meter meter, FurionCacheEvictionContext context)
    {
        var instrumentsField = typeof(Meter).GetField("_instruments", BindingFlags.Instance | BindingFlags.NonPublic);
        if (instrumentsField is null)
        {
            if (!context.MissingTargets.Contains(InstrumentsTargetName))
            {
                context.ReportMissingTarget(InstrumentsTargetName);
            }

            return MeterOwnership.None;
        }

        if (instrumentsField.GetValue(meter) is not IEnumerable<Instrument> instruments)
        {
            return MeterOwnership.None;
        }

        var hasOwnedCallback = false;
        var blocked = false;
        foreach (var instrument in instruments)
        {
            var hasCallback = false;
            foreach (var field in GatherInstanceFields(instrument.GetType()))
            {
                if (field.GetValue(instrument) is not Delegate callback)
                {
                    continue;
                }

                hasCallback = true;
                if (!DelegateReferencesContext(callback, context.LoadContext))
                {
                    blocked = true;
                    continue;
                }

                hasOwnedCallback = true;
            }

            if (!hasCallback)
            {
                blocked = true;
            }
        }

        if (!hasOwnedCallback)
        {
            return MeterOwnership.None;
        }

        return blocked ? MeterOwnership.Shared : MeterOwnership.Exclusive;
    }

    /// <summary>
    /// 指标仪表归属分类
    /// </summary>
    private enum MeterOwnership
    {
        /// <summary>
        /// 没有插件回调
        /// </summary>
        None,

        /// <summary>
        /// 全部仪器与回调只属于目标插件
        /// </summary>
        Exclusive,

        /// <summary>
        /// 含有宿主仪器、宿主回调或归属不明的仪器
        /// </summary>
        Shared
    }
}
