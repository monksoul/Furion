// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查指标仪表的观测回调是否持有插件
/// </summary>
/// <remarks>
/// 只读扫描，不释放仪表。
/// </remarks>
internal sealed class FurionMetricsResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 单次扫描时间上限，500 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(500);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.Metrics;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
        => InspectOutcome(pluginId, unloadedContext).Leak;

    /// <inheritdoc />
    public FurionPluginResidueProbeOutcome InspectOutcome(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out var loadContext))
        {
            return FurionPluginResidueProbeOutcome.Clean;
        }

        var meterType = FurionCacheReflection.FindTypeByName(FurionCacheAnchorTargets.Metrics);
        var metersField = meterType?.GetField("s_allMeters", FurionCacheReflection.StaticMembers);
        if (metersField?.GetValue(null) is not IEnumerable meters)
        {
            return FurionPluginResidueProbeOutcome.Incomplete($"{FurionCacheAnchorTargets.Metrics}.s_allMeters could not be enumerated");
        }

        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, s_scanBudget.TotalSeconds * Stopwatch.Frequency);
        var retainedCount = 0;
        var details = new List<string>();
        var truncated = false;
        string? scanError = null;
        try
        {
            foreach (var meter in meters.Cast<object?>().ToArray())
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                {
                    truncated = true;
                    break;
                }

                if (meter is null)
                {
                    continue;
                }

                var meterName = meter.GetType().GetProperty("Name", FurionCacheReflection.InstanceMembers)?.GetValue(meter) as string ?? meter.GetType().Name;
                var instrumentsField = FurionCacheReflection.FindInstanceFieldInHierarchy(meter.GetType(), "_instruments");
                if (instrumentsField is null)
                {
                    return FurionPluginResidueProbeOutcome.Incomplete("Meter._instruments could not be resolved");
                }

                if (instrumentsField.GetValue(meter) is not IEnumerable instruments)
                {
                    continue;
                }

                foreach (var instrument in instruments.Cast<object?>().ToArray())
                {
                    if (instrument is null)
                    {
                        continue;
                    }

                    if (Stopwatch.GetTimestamp() >= deadline)
                    {
                        truncated = true;
                        break;
                    }

                    if (!HasOwnedCallback(instrument, loadContext))
                    {
                        continue;
                    }

                    retainedCount++;
                    var instrumentName = instrument.GetType().GetProperty("Name", FurionCacheReflection.InstanceMembers)?.GetValue(instrument) as string ?? instrument.GetType().Name;
                    if (details.Count < 5)
                    {
                        details.Add($"{meterName}/{instrumentName}");
                    }
                }

                if (truncated)
                {
                    break;
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            scanError = exception.GetType().Name;
            details.Add($"scan failed with {scanError}");
        }

        if (truncated)
        {
            details.Add("scan truncated at its time budget");
        }

        if (retainedCount > 0)
        {
            return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
                Source,
                "A metrics meter still holds observation callbacks of the unloaded load context. Dispose the meter before deactivation, or keep host meters free of plugin callbacks.",
                retainedCount,
                string.Join("; ", details)));
        }

        if (scanError is not null)
        {
            return FurionPluginResidueProbeOutcome.Incomplete($"The metrics meter scan failed with {scanError}");
        }

        return truncated
            ? FurionPluginResidueProbeOutcome.Incomplete("The metrics meter scan reached its time budget before all meters were inspected")
            : FurionPluginResidueProbeOutcome.Clean;
    }

    /// <summary>
    /// 判断仪器是否持有插件观测回调
    /// </summary>
    /// <param name="instrument">计量仪器</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>持有插件回调时返回真</returns>
    private static bool HasOwnedCallback(object instrument, AssemblyLoadContext loadContext)
    {
        foreach (var field in FurionCacheReflection.GatherInstanceFields(instrument.GetType()))
        {
            object? value;
            try
            {
                value = field.GetValue(instrument);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            if (value is Delegate callback && FurionCacheReflection.DelegateReferencesContext(callback, loadContext))
            {
                return true;
            }
        }

        return false;
    }
}
