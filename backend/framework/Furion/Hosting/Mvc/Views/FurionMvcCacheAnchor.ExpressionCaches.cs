// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Razor.Hosting;
using System.Collections;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 清理 MVC 类型缓存中插件条目的锚点
/// </summary>
/// <remarks>
/// 插件卸载时清理实例缓存，静态缓存只剔除归属被卸载插件的条目。
/// 缓存字段在框架内部类型里，字段名随版本可能变化，清不到时只告警。
/// 目标取不到或无法安全改写时记为剔除失败，程序集可能保留引用到进程重启。
/// </remarks>
internal sealed partial class FurionMvcCacheAnchor
{
    /// <summary>
    /// 剔除逐模型表达式缓存的时间上限
    /// </summary>
    private static readonly long s_expressionEvictionBudgetTicks = Stopwatch.Frequency / 10;

    /// <summary>
    /// 清空表达式编译器的插件静态缓存
    /// </summary>
    /// <remarks>
    /// 剔除时间超出上限时停止，未清完的等宿主重启回收。
    /// </remarks>
    /// <param name="context">缓存剔除上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    private static void EvictCompiledExpressionCaches(FurionCacheEvictionContext context, ILogger? logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        var loadContext = context.LoadContext;
        try
        {
            if (!HasCompiledViews(loadContext))
            {
                logger?.LogDebug(
                    "Compiled expression cache eviction of context {ContextName} skipped: the plugin has no compiled Razor views.",
                    loadContext.Name);
                return;
            }

            var compilerType = FindTypeByName(FurionCacheAnchorTargets.CachedExpressionCompiler);
            if (compilerType is null)
            {
                context.ReportMissingTarget(FurionCacheAnchorTargets.CachedExpressionCompiler);
                logger?.LogWarning(
                    "The required MVC cache eviction target {TargetType} was not found; the removed plugin assembly may stay referenced until the process restarts.",
                    FurionCacheAnchorTargets.CachedExpressionCompiler);
                return;
            }

            var outcome = ClearExpressionCaches(loadContext, compilerType, logger);
            logger?.LogInformation(
                "Compiled expression cache eviction of context {ContextName} closed {ClosedTypes} type or types, cleared {ClearedTables} table or tables and removed {Entries} entry or entries.",
                loadContext.Name,
                outcome.ClosedTypes,
                outcome.ClearedTables,
                outcome.Entries);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the compiled expression cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空表达式编译器的逐模型缓存
    /// </summary>
    /// <remarks>
    /// 剔除时间超出上限时停止，未清完的等宿主重启回收。
    /// </remarks>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <returns>封闭类型数、清空表数、移除条目数与是否截断</returns>
    internal static (int ClosedTypes, int ClearedTables, int Entries, bool Truncated) ClearExpressionCaches(
        AssemblyLoadContext loadContext, Type compilerType, ILogger? logger)
    {
        var pairs = PrepareExpressionCachePairs(loadContext);
        var cleared = 0;
        var entries = 0;
        var closedTypes = 0;
        var truncated = false;
        var deadline = Stopwatch.GetTimestamp() + s_expressionEvictionBudgetTicks;
        foreach (var (modelType, resultType) in pairs)
        {
            if ((closedTypes & 31) == 0 && Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            Type closedType;
            try
            {
                closedType = compilerType.MakeGenericType(modelType, resultType);
            }
            catch (ArgumentException)
            {
                continue;
            }
            catch (TypeLoadException)
            {
                continue;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger?.LogDebug(exception,
                    "Skipping one closed expression cache type while evicting a removed plugin.");
                continue;
            }

            closedTypes++;
            try
            {
                cleared += ClearStaticDictionaries(closedType, logger, out var fieldEntries);
                entries += fieldEntries;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger?.LogDebug(exception,
                    "Clearing one closed expression cache type failed; the remaining types continue.");
            }
        }

        if (truncated)
        {
            logger?.LogDebug(
                "Compiled expression cache eviction of context {ContextName} reached its time budget; remaining closed types are left to the pending-restart safety net.",
                loadContext.Name);
        }

        return (closedTypes, cleared, entries, truncated);
    }

    /// <summary>
    /// 准备逐模型表达式缓存的封闭类型候选
    /// </summary>
    /// <remarks>
    /// 候选覆盖插件类型、插件属性类型与视图渲染使用的模型泛型。
    /// 调用方必须自行限时。
    /// </remarks>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>模型类型与结果类型组合</returns>
    private static IEnumerable<(Type Model, Type Result)> PrepareExpressionCachePairs(AssemblyLoadContext loadContext)
    {
        var models = new List<Type> { typeof(object) };
        var results = new List<Type> { typeof(object) };
        var seenModels = new HashSet<Type> { typeof(object) };
        var seenResults = new HashSet<Type> { typeof(object) };
        foreach (var assembly in loadContext.Assemblies)
        {
            foreach (var type in GetAccessibleTypes(assembly))
            {
                if (type.IsGenericTypeDefinition || type.ContainsGenericParameters || type.IsInterface)
                {
                    continue;
                }

                if (seenModels.Add(type))
                {
                    models.Add(type);
                }

                if (seenResults.Add(type))
                {
                    results.Add(type);
                }

                foreach (var property in type.GetProperties(InstanceMembers))
                {
                    AddResultType(property.PropertyType, results, seenResults);
                }

                AddResultType(CloseModelGeneric(FurionCacheAnchorTargets.HtmlHelper, type), results, seenResults);
                AddResultType(CloseModelGeneric(FurionCacheAnchorTargets.ViewDataDictionary, type), results, seenResults);
            }
        }

        var seenPairs = new HashSet<(Type Model, Type Result)>();
        foreach (var result in results)
        {
            if (seenPairs.Add((typeof(object), result)))
            {
                yield return (typeof(object), result);
            }
        }

        foreach (var model in models)
        {
            if (seenPairs.Add((model, typeof(object))))
            {
                yield return (model, typeof(object));
            }
        }

        foreach (var model in models)
        {
            foreach (var result in results)
            {
                if (seenPairs.Add((model, result)))
                {
                    yield return (model, result);
                }
            }
        }
    }

    /// <summary>
    /// 扫描逐模型表达式缓存里非空的静态字典
    /// </summary>
    /// <remarks>
    /// 只读扫描，不改写缓存。
    /// </remarks>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="deadline">扫描截止时间戳</param>
    /// <param name="references">命中静态字典的追加目标</param>
    /// <returns>是否因时间上限提前结束</returns>
    internal static bool FindExpressionCacheReferences(AssemblyLoadContext loadContext, long deadline,
        List<StaticCacheReference> references)
    {
        var compilerType = FindTypeByName(FurionCacheAnchorTargets.CachedExpressionCompiler);
        if (compilerType is null)
        {
            return false;
        }

        var truncated = false;
        var inspected = 0;
        foreach (var (modelType, resultType) in PrepareExpressionCachePairs(loadContext))
        {
            if ((inspected & 31) == 0 && Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            Type closedType;
            try
            {
                closedType = compilerType.MakeGenericType(modelType, resultType);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            inspected++;
            foreach (var field in closedType.GetFields(StaticMembers))
            {
                try
                {
                    var count = ReadDictionaryEntryCount(field.GetValue(null));
                    if (count > 0)
                    {
                        references.Add(new StaticCacheReference(closedType.FullName + "." + field.Name, count));
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        return truncated;
    }

    /// <summary>
    /// 记录一个可作为表达式结果类型的类型
    /// </summary>
    /// <param name="type">结果类型，空表示跳过</param>
    /// <param name="results">结果类型清单</param>
    /// <param name="seen">已记录的结果类型</param>
    private static void AddResultType(Type? type, List<Type> results, HashSet<Type> seen)
    {
        if (type is null || type.ContainsGenericParameters || type == typeof(void))
        {
            return;
        }

        if (seen.Add(type))
        {
            results.Add(type);
        }
    }

    /// <summary>
    /// 把单参数框架泛型的类型实参换成插件类型
    /// </summary>
    /// <param name="targetName">框架泛型类型全名</param>
    /// <param name="modelType">插件类型</param>
    /// <returns>封闭类型，目标或封闭失败时为空</returns>
    private static Type? CloseModelGeneric(string targetName, Type modelType)
    {
        var target = FindTypeByName(targetName);
        if (target is null || !target.IsGenericTypeDefinition)
        {
            return null;
        }

        try
        {
            return target.MakeGenericType(modelType);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (TypeLoadException)
        {
            return null;
        }
    }

    /// <summary>
    /// 判断插件是否带预编译 Razor 视图
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>任一程序集带预编译视图返回真</returns>
    private static bool HasCompiledViews(AssemblyLoadContext loadContext)
    {
        foreach (var assembly in loadContext.Assemblies)
        {
            try
            {
                if (assembly.GetCustomAttributes(typeof(RazorCompiledItemAttribute), inherit: false).Length > 0)
                {
                    return true;
                }
            }
            catch (Exception)
            {
            }
        }

        return false;
    }

    /// <summary>
    /// 清空闭合泛型静态类的静态字典
    /// </summary>
    /// <param name="closedType">闭合泛型类型</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="entries">清空的条目总数</param>
    /// <returns>清空的字典数量</returns>
    private static int ClearStaticDictionaries(Type closedType, ILogger? logger, out int entries)
    {
        var cleared = 0;
        entries = 0;
        foreach (var field in closedType.GetFields(StaticMembers))
        {
            try
            {
                var value = field.GetValue(null);
                var count = ReadDictionaryEntryCount(value);
                if (!TryClearDictionary(value))
                {
                    continue;
                }

                cleared++;
                entries += count;
                if (count > 0)
                {
                    logger?.LogDebug("Cleared expression cache {ClosedType}.{Field} with {Count} entry or entries.",
                        closedType.FullName, field.Name, count);
                }
            }
            catch (Exception)
            {
            }
        }

        return cleared;
    }

    /// <summary>
    /// 读取字典对象的条目数
    /// </summary>
    /// <param name="value">待读取对象</param>
    /// <returns>条目数，非字典或读取失败返回零</returns>
    private static int ReadDictionaryEntryCount(object? value)
    {
        return value switch
        {
            IDictionary dictionary => dictionary.Count,
            null => 0,
            _ => value.GetType().GetProperty("Count", InstanceMembers)?.GetValue(value) is int count ? count : 0
        };
    }
}
