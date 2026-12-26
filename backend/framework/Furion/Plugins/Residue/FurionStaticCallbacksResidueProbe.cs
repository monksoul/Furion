// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查静态事件与静态回调是否还持有插件
/// </summary>
/// <remarks>
/// 只读扫描，不移除处理器。
/// </remarks>
internal sealed class FurionStaticCallbacksResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 单次扫描时间上限，750 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(750);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.StaticCallbacks;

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

        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, s_scanBudget.TotalSeconds * Stopwatch.Frequency);
        var details = new List<string>();
        var retained = 0;
        var truncated = false;
        var unverified = 0;
        try
        {
            var seen = new HashSet<FieldInfo>();
            foreach (var field in FurionStaticCallbackReflection.GetStaticHostFields())
            {
                if (seen.Add(field))
                {
                    retained += CountFieldHandlers(field, null, $"static field {field.DeclaringType?.FullName}.{field.Name}", loadContext, details, ref unverified);
                }
            }

            var fields = FurionStaticCallbackReflection.GetStaticFields(null, out var discoveryTruncated, deadline);
            truncated = discoveryTruncated;
            foreach (var field in fields)
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                {
                    truncated = true;
                    break;
                }

                if (!seen.Add(field))
                {
                    continue;
                }

                retained += CountFieldHandlers(field, null, $"static field {field.DeclaringType?.FullName}.{field.Name}", loadContext, details, ref unverified);
            }

            if (!truncated)
            {
                foreach (var (name, _, target) in FurionStaticCallbackReflection.GetInstanceHosts())
                {
                    foreach (var field in FurionCacheReflection.GatherInstanceFields(target.GetType()))
                    {
                        if (Stopwatch.GetTimestamp() >= deadline)
                        {
                            truncated = true;
                            break;
                        }

                        if (!typeof(Delegate).IsAssignableFrom(field.FieldType))
                        {
                            continue;
                        }

                        retained += CountFieldHandlers(field, target, $"{name}.{field.Name}", loadContext, details, ref unverified);
                    }

                    if (truncated)
                    {
                        break;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            unverified++;
            details.Add($"scan failed with {exception.GetType().Name}");
        }

        if (retained > 0)
        {
            var summary = new List<string>(details.Take(5));
            if (truncated)
            {
                summary.Add("scan truncated at its time budget");
            }

            if (unverified > 0)
            {
                summary.Add($"{unverified} field or fields could not be inspected safely");
            }

            return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
                Source,
                "Process-wide static events or static callbacks still reference the unloaded load context. Unsubscribe from static events and clear static callback caches before deactivation.",
                retained,
                string.Join("; ", summary)));
        }

        return truncated || unverified > 0
            ? FurionPluginResidueProbeOutcome.Incomplete($"The static-callback scan was incomplete: truncated={truncated}, unverified={unverified}")
            : FurionPluginResidueProbeOutcome.Clean;
    }

    /// <summary>
    /// 统计单个字段里归属插件的处理器或订阅
    /// </summary>
    /// <param name="field">回调字段</param>
    /// <param name="target">字段所在实例，静态字段为空</param>
    /// <param name="label">命中位置说明</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="details">命中明细</param>
    /// <param name="unverified">无法检查的字段数</param>
    /// <returns>处理器或订阅数</returns>
    private static int CountFieldHandlers(FieldInfo field, object? target, string label, AssemblyLoadContext loadContext, List<string> details, ref int unverified)
    {
        try
        {
            var value = field.GetValue(target);
            if (value is null)
            {
                return 0;
            }

            var count = 0;
            if (value is Delegate callback)
            {
                foreach (var handler in callback.GetInvocationList())
                {
                    if (FurionCacheReflection.DelegateReferencesContext(handler, loadContext))
                    {
                        count++;
                    }
                }
            }
            else if (value is IDictionary dictionary && FurionStaticCallbackReflection.IsDelegateKeyedDictionary(field, value))
            {
                foreach (var key in dictionary.Keys)
                {
                    if (key is not null && FurionCacheReflection.KeyReferencesContext(key, loadContext))
                    {
                        count++;
                    }
                }
            }

            if (count > 0 && details.Count < 5)
            {
                details.Add($"{label} ({count})");
            }

            return count;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            unverified++;
            return 0;
        }
    }
}
