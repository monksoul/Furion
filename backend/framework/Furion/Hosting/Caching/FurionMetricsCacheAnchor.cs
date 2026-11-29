// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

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
            if (!OwnsCallback(meter, context))
            {
                continue;
            }

            try
            {
                meter.Dispose();
                disposed++;
            }
            catch (Exception exception)
            {
                logger?.LogDebug(exception, "Disposing a metrics meter of plugin {PluginId} failed; that meter may keep the assembly referenced until the process restarts.", context.PluginId);
            }
        }

        logger?.LogDebug("Disposed {Count} metrics meter or meters of plugin {PluginId}.", disposed, context.PluginId);
    }

    /// <summary>
    /// 判断仪表观测回调是否全来自目标上下文
    /// </summary>
    /// <remarks>
    /// 没有回调或混入其他上下文时返回假。
    /// 取不到观测集合字段时登记缺失目标，仪表保留。
    /// </remarks>
    /// <param name="meter">指标仪表</param>
    /// <param name="context">插件缓存失效上下文</param>
    /// <returns>回调全部属于目标上下文时返回真</returns>
    private static bool OwnsCallback(Meter meter, FurionCacheEvictionContext context)
    {
        var instrumentsField = typeof(Meter).GetField("_instruments", BindingFlags.Instance | BindingFlags.NonPublic);
        if (instrumentsField?.GetValue(meter) is not IEnumerable<Instrument> instruments)
        {
            if (!context.MissingTargets.Contains(InstrumentsTargetName))
            {
                context.ReportMissingTarget(InstrumentsTargetName);
            }

            return false;
        }

        var sawCallback = false;
        foreach (var instrument in instruments)
        {
            foreach (var field in instrument.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (field.GetValue(instrument) is not Delegate callback)
                {
                    continue;
                }

                sawCallback = true;
                if (callback.Method.DeclaringType is not { } declaringType || !context.Owns(declaringType))
                {
                    return false;
                }
            }
        }

        return sawCallback;
    }
}
