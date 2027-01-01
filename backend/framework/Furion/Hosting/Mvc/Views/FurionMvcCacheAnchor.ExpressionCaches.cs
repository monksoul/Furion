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
/// 缓存字段在框架内部类型里，字段名随版本可能变化。
/// 清理抛错、目标取不到或无法安全改写时记为剔除失败，程序集可能保留引用到进程重启。
/// </remarks>
internal sealed partial class FurionMvcCacheAnchor
{
    /// <summary>
    /// 剔除逐模型表达式缓存的时间上限
    /// </summary>
    private static readonly long s_expressionEvictionBudgetTicks = Stopwatch.Frequency / 2;

    /// <summary>
    /// 表达式属性链的最大展开层数，5 层
    /// </summary>
    private const int MaxExpressionChainDepth = 5;

    /// <summary>
    /// 清空表达式编译器的插件静态缓存
    /// </summary>
    /// <remarks>
    /// 剔除时间超出上限时停止并登记失败，未清完的等宿主重启回收。
    /// 候选不完整时同样登记失败，报告不再冒充扫完。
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

            var outcome = ClearExpressionCaches(loadContext, compilerType, logger, context);
            if (outcome.Truncated)
            {
                context.ReportFailure("compiled expression cache eviction reached its time budget");
            }

            if (outcome.IncompleteReason is { } incompleteReason)
            {
                context.ReportFailure("compiled expression cache candidates were incomplete: " + incompleteReason);
                logger?.LogWarning(
                    "Compiled expression cache candidates of context {ContextName} were incomplete because {Reason}; closed caches outside the candidate set stay referenced until the process restarts.",
                    loadContext.Name,
                    incompleteReason);
            }

            logger?.LogInformation(
                "Compiled expression cache eviction of context {ContextName} closed {ClosedTypes} type or types, cleared {ClearedTables} table or tables and removed {Entries} entry or entries.",
                loadContext.Name,
                outcome.ClosedTypes,
                outcome.ClearedTables,
                outcome.Entries);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.ReportFailure($"compiled expression cache eviction failed with {exception.GetType().Name}");
            logger?.LogWarning(exception,
                "Clearing the compiled expression cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空表达式编译器的逐模型缓存
    /// </summary>
    /// <remarks>
    /// 剔除时间超出上限时停止，未清完的等宿主重启回收。
    /// 候选不完整时在结果里写明说明，调用方按未完成处理。
    /// </remarks>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="context">缓存剔除上下文，空时只记日志不上报失败</param>
    /// <returns>封闭类型数、清空表数、移除条目数、是否截断与候选不完整的说明</returns>
    internal static (int ClosedTypes, int ClearedTables, int Entries, bool Truncated, string? IncompleteReason) ClearExpressionCaches(
        AssemblyLoadContext loadContext, Type compilerType, ILogger? logger, FurionCacheEvictionContext? context = null)
    {
        var candidates = PrepareExpressionCachePairs(loadContext);
        var cleared = 0;
        var entries = 0;
        var closedTypes = 0;
        var truncated = false;
        var deadline = Stopwatch.GetTimestamp() + s_expressionEvictionBudgetTicks;
        foreach (var (modelType, resultType) in candidates.Pairs)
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
                context?.ReportFailure($"compiled expression cache {closedType.FullName} eviction failed with {exception.GetType().Name}");
                logger?.LogWarning(exception,
                    "Clearing one closed expression cache type failed; the remaining types continue.");
            }
        }

        if (truncated)
        {
            logger?.LogDebug(
                "Compiled expression cache eviction of context {ContextName} reached its time budget; remaining closed types are left to the pending-restart safety net.",
                loadContext.Name);
        }

        return (closedTypes, cleared, entries, truncated, candidates.IncompleteReason);
    }

    /// <summary>
    /// 准备逐模型表达式缓存的封闭类型候选
    /// </summary>
    /// <remarks>
    /// 候选取模型自身、属性链前 5 层的属性类型、视图泛型与 <c>object</c> 结果。
    /// 模型为 <c>object</c> 时配对全部引用插件的结果类型，属性图里引用插件的类型同时作为模型候选。
    /// 调用方必须自行限时。
    /// </remarks>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>候选集合，枚举期间可能标记不完整</returns>
    private static ExpressionCacheCandidates PrepareExpressionCachePairs(AssemblyLoadContext loadContext)
    {
        var models = new List<Type> { typeof(object) };
        var seenModels = new HashSet<Type> { typeof(object) };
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
            }
        }

        var candidates = new ExpressionCacheCandidates();
        candidates.Pairs = EnumeratePairs(loadContext, models, candidates);
        return candidates;
    }

    /// <summary>
    /// 枚举模型类型与结果类型组合
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="models">插件模型类型与 <c>object</c></param>
    /// <param name="candidates">候选集合，枚举期间标记不完整</param>
    /// <returns>模型类型与结果类型组合</returns>
    private static IEnumerable<(Type Model, Type Result)> EnumeratePairs(AssemblyLoadContext loadContext,
        List<Type> models, ExpressionCacheCandidates candidates)
    {
        var contextResults = new List<Type>();
        var seenContextResults = new HashSet<Type>();
        var declaredModels = new HashSet<Type>(models);
        foreach (var model in models)
        {
            yield return (model, model);
            yield return (model, typeof(object));
            if (TypeReferencesContext(model, loadContext) && seenContextResults.Add(model))
            {
                contextResults.Add(model);
            }

            var seen = new HashSet<Type>();
            foreach (var resultType in EnumerateChainResultTypes(model, seen, candidates))
            {
                yield return (model, resultType);
                if (TypeReferencesContext(resultType, loadContext) && seenContextResults.Add(resultType))
                {
                    contextResults.Add(resultType);
                }
            }

            foreach (var closed in new[]
                     {
                         CloseModelGeneric(FurionCacheAnchorTargets.HtmlHelper, model),
                         CloseModelGeneric(FurionCacheAnchorTargets.ViewDataDictionary, model)
                     })
            {
                if (closed is not null && seen.Add(closed))
                {
                    yield return (model, closed);
                }
            }
        }

        foreach (var result in contextResults)
        {
            if (declaredModels.Contains(result))
            {
                continue;
            }

            yield return (result, result);
            yield return (result, typeof(object));
        }

        foreach (var result in contextResults)
        {
            yield return (typeof(object), result);
        }
    }

    /// <summary>
    /// 枚举模型属性链上的结果类型
    /// </summary>
    /// <remarks>
    /// 只产出可作结果类型的属性类型。
    /// 层数到顶仍有未展开的属性类型时标记候选不完整。
    /// </remarks>
    /// <param name="model">起始模型类型</param>
    /// <param name="seen">本模型已产出的结果类型</param>
    /// <param name="candidates">候选集合，枚举期间标记不完整</param>
    /// <returns>属性链上的结果类型</returns>
    private static IEnumerable<Type> EnumerateChainResultTypes(Type model, HashSet<Type> seen,
        ExpressionCacheCandidates candidates)
    {
        var pending = new Queue<(Type Type, int Depth)>();
        pending.Enqueue((model, 0));
        while (pending.Count > 0)
        {
            var (current, depth) = pending.Dequeue();
            if (depth >= MaxExpressionChainDepth)
            {
                if (HasUnexpandedPropertyType(current, seen))
                {
                    candidates.MarkIncomplete(
                        $"the property chain of {model.FullName} stopped at {MaxExpressionChainDepth} level(s)");
                }

                continue;
            }

            PropertyInfo[] properties;
            try
            {
                properties = current.GetProperties(InstanceMembers);
            }
            catch (Exception exception) when (exception is TypeLoadException or FileNotFoundException or NotSupportedException)
            {
                continue;
            }

            foreach (var property in properties)
            {
                var resultType = property.PropertyType;
                if (resultType.ContainsGenericParameters || resultType == typeof(void) || !seen.Add(resultType))
                {
                    continue;
                }

                yield return resultType;
                pending.Enqueue((resultType, depth + 1));
            }
        }
    }

    /// <summary>
    /// 判断类型是否还有未展开的属性类型
    /// </summary>
    /// <param name="type">待判断类型</param>
    /// <param name="seen">已产出的结果类型</param>
    /// <returns>存在未展开的属性类型时返回真</returns>
    private static bool HasUnexpandedPropertyType(Type type, HashSet<Type> seen)
    {
        PropertyInfo[] properties;
        try
        {
            properties = type.GetProperties(InstanceMembers);
        }
        catch (Exception exception) when (exception is TypeLoadException or FileNotFoundException or NotSupportedException)
        {
            return false;
        }

        foreach (var property in properties)
        {
            var resultType = property.PropertyType;
            if (!resultType.ContainsGenericParameters && resultType != typeof(void) && !seen.Contains(resultType))
            {
                return true;
            }
        }

        return false;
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
    /// 扫描逐模型表达式缓存里非空的静态字典
    /// </summary>
    /// <remarks>
    /// 只读扫描，不改写缓存。
    /// 候选不完整时按未完成返回，零命中也不当作干净。
    /// </remarks>
    /// <param name="loadContext">待检查的装载上下文</param>
    /// <param name="deadline">扫描截止时间戳</param>
    /// <param name="references">命中静态字典的追加目标</param>
    /// <returns>是否因时间上限未完成与候选不完整的说明</returns>
    internal static (bool Truncated, string? IncompleteReason) FindExpressionCacheReferences(
        AssemblyLoadContext loadContext, long deadline, List<StaticCacheReference> references)
    {
        var compilerType = FindTypeByName(FurionCacheAnchorTargets.CachedExpressionCompiler);
        if (compilerType is null)
        {
            return (false, "the compiled expression cache target " + FurionCacheAnchorTargets.CachedExpressionCompiler + " could not be resolved");
        }

        var candidates = PrepareExpressionCachePairs(loadContext);
        var truncated = false;
        var inspected = 0;
        foreach (var (modelType, resultType) in candidates.Pairs)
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

        return (truncated, candidates.IncompleteReason);
    }

    /// <summary>
    /// 判断插件是否带预编译 Razor 视图
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>任一程序集带预编译视图返回真</returns>
    internal static bool HasCompiledViews(AssemblyLoadContext loadContext)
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

    /// <summary>
    /// 逐模型表达式缓存的封闭类型候选
    /// </summary>
    /// <remarks>
    /// 候选只能靠枚举可能组合得到，枚举期间可能发现覆盖不全。
    /// 不完整说明随候选一起交给调用方，调用方不得当作扫完。
    /// </remarks>
    internal sealed class ExpressionCacheCandidates
    {
        /// <summary>
        /// 模型类型与结果类型组合
        /// </summary>
        internal IEnumerable<(Type Model, Type Result)> Pairs { get; set; } = [];

        /// <summary>
        /// 候选不完整的说明，完整时为空
        /// </summary>
        internal string? IncompleteReason { get; private set; }

        /// <summary>
        /// 标记候选不完整
        /// </summary>
        /// <remarks>
        /// 只保留第一条说明。
        /// </remarks>
        /// <param name="reason">不完整的说明</param>
        /// <exception cref="ArgumentNullException">说明为空时抛出</exception>
        /// <exception cref="ArgumentException">说明为空或只含空白时抛出</exception>
        internal void MarkIncomplete(string reason)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reason);
            IncompleteReason ??= reason;
        }
    }
}
