// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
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
internal sealed partial class FurionMvcCacheAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// 各缓存宿主类型的实例并发字典字段
    /// </summary>
    private static readonly ConcurrentDictionary<Type, FieldInfo[]> s_instanceDictionaryFields = new();

    /// <summary>
    /// 各控制器激活器类型的实例字段
    /// </summary>
    private static readonly ConcurrentDictionary<Type, FieldInfo[]> s_activatorFields = new();

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var services = context.Services;
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.Mvc);
        logger?.LogDebug("MVC cache eviction of plugin {PluginId} started.", context.PluginId);

        TryEvict(services, logger, "model binder cache", static provider => provider.GetService<IModelBinderFactory>(),
            host => ClearConcurrentDictionaries(host, s_instanceDictionaryFields));
        TryEvict(services, logger, "model metadata cache",
            static provider => provider.GetService<IModelMetadataProvider>(),
            host => ClearConcurrentDictionaries(host, s_instanceDictionaryFields));
        EvictControllerActivatorCache(services, logger);
        EvictControllerInvokerCache(services, logger);
        EvictDynamicControllerCaches(services, logger);
        EvictRazorViewCaches(context, logger);
        EvictParameterBindingCache(context, logger);
        EvictCompiledExpressionCaches(context.LoadContext, logger);
        EvictClientValidatorCache(context, logger);
        EvictObjectValidatorCache(services, logger);
        EvictDependencyInjectionCallSiteCache(services, context, logger);
        EvictStaticTypeCaches(context, logger);
        EvictPropertyHelperCache(context, logger);
    }

    /// <summary>
    /// 清空控制器调用器缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictControllerInvokerCache(IServiceProvider services, ILogger? logger)
    {
        var factory = services.GetService<IActionInvokerFactory>();
        if (factory is null)
        {
            return;
        }

        try
        {
            var cleared = 0;
            foreach (var field in GatherInstanceFields(factory.GetType()))
            {
                if (field.GetValue(factory) is { } value
                    && string.Equals(value.GetType().Name, "ControllerActionInvokerCache", StringComparison.Ordinal))
                {
                    cleared += ClearConcurrentDictionaries(value, s_instanceDictionaryFields);
                }
            }

            logger?.LogDebug("Controller invoker cache eviction cleared {Count} table(s).", cleared);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the MVC controller invoker cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空动态控制器端点选择器缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictDynamicControllerCaches(IServiceProvider services, ILogger? logger)
    {
        try
        {
            var cleared = 0;
            foreach (var policy in services.GetServices<MatcherPolicy>())
            {
                if (policy.GetType().Name is not ("DynamicControllerEndpointMatcherPolicy"
                    or "DynamicControllerEndpointSelectorCache"))
                {
                    continue;
                }

                cleared += ClearConcurrentDictionaries(policy, s_instanceDictionaryFields);
            }

            logger?.LogDebug("Dynamic controller endpoint cache eviction cleared {Count} table(s).", cleared);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the dynamic controller endpoint cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空单个 MVC 服务的并发字典缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="label">缓存名称</param>
    /// <param name="resolve">服务解析委托</param>
    /// <param name="clear">清空动作</param>
    private static void TryEvict(IServiceProvider services, ILogger? logger, string label,
        Func<IServiceProvider, object?> resolve, Func<object, int> clear)
    {
        var host = resolve(services);
        if (host is null)
        {
            return;
        }

        try
        {
            var count = clear(host);
            logger?.LogDebug("MVC {Cache} eviction cleared {Count} table(s).", label, count);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing MVC {Cache} failed; the removed plugin assembly may stay referenced until the process restarts.",
                label);
        }
    }

    /// <summary>
    /// 清空控制器激活器的对象工厂缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictControllerActivatorCache(IServiceProvider services, ILogger? logger)
    {
        if (services.GetService<IControllerActivator>() is not { } activator)
        {
            return;
        }

        try
        {
            var cleared = 0;
            foreach (var field in s_activatorFields.GetOrAdd(activator.GetType(), GatherInstanceFields))
            {
                if (field.GetValue(activator) is not { } value)
                {
                    continue;
                }

                if (string.Equals(value.GetType().Name, "TypeActivatorCache", StringComparison.Ordinal))
                {
                    cleared += ClearConcurrentDictionaries(value, s_instanceDictionaryFields);
                }
            }

            logger?.LogDebug("Controller activator cache eviction cleared {Count} table(s).", cleared);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the MVC controller activator cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 剔除 Razor 视图缓存中插件条目
    /// </summary>
    /// <remarks>
    /// 视图位置缓存整体清空，其余按装载上下文剔除。
    /// </remarks>
    /// <param name="context">缓存剔除上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictRazorViewCaches(FurionCacheEvictionContext context, ILogger? logger)
    {
        EvictCompiledViewCache(context.LoadContext, context.Services, logger);
        EvictViewLocationCache(context.Services, logger);
        EvictPageActivatorCache(context.Services, logger);
        EvictModelExpressionCache(context.Services, logger);
        EvictTagHelperCache(context.LoadContext, context.Services, logger);
    }

    /// <summary>
    /// 剔除编译视图缓存中插件条目
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictCompiledViewCache(AssemblyLoadContext loadContext, IServiceProvider services,
        ILogger? logger)
    {
        try
        {
            var compilerProvider = services.GetService<IViewCompilerProvider>();
            var compiler = compilerProvider?.GetType().GetField("_compiler", InstanceMembers)
                ?.GetValue(compilerProvider);

            var normalizedCache =
                compiler?.GetType().GetField("_normalizedPathCache", InstanceMembers)
                    ?.GetValue(compiler) as IDictionary;
            if (compiler?.GetType().GetField("_compiledViews", InstanceMembers)?.GetValue(compiler) is not IDictionary
                compiledViews)
            {
                return;
            }

            var compiledViewsField = compiler.GetType().GetField("_compiledViews", InstanceMembers)!;
            if (!TryReplaceOwnedEntries(
                    compiledViewsField,
                    compiler,
                    key => compiledViews[key] is Task<CompiledViewDescriptor>
                    {
                        IsCompleted: true, IsFaulted: false, IsCanceled: false, Result.Type: { } viewType
                    } && ReferenceEquals(AssemblyLoadContext.GetLoadContext(viewType.Assembly), loadContext),
                    out var removed))
            {
                logger?.LogWarning(
                    "The compiled Razor view cache could not be replaced safely; the removed plugin assembly may stay referenced until the process restarts.");
                return;
            }

            if (normalizedCache is not null && compiler.GetType().GetField("_normalizedPathCache", InstanceMembers) is { } normalizedField)
            {
                _ = TryReplaceOwnedEntries(normalizedField, compiler, static _ => true, out _);
            }

            if (removed > 0)
            {
                logger?.LogDebug("Removed {Count} compiled Razor view or views of the removed plugin.", removed);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the compiled Razor view cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空 Razor 视图位置内存缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictViewLocationCache(IServiceProvider services, ILogger? logger)
    {
        try
        {
            var engine = services.GetService<IRazorViewEngine>();
            var cache =
                engine?.GetType().GetProperty("ViewLookupCache", InstanceMembers)?.GetValue(engine) as MemoryCache;
            cache?.Clear();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the Razor view location cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空 Razor 页面激活器缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictPageActivatorCache(IServiceProvider services, ILogger? logger)
    {
        try
        {
            var activator = services.GetService<IRazorPageActivator>();
            var activationInfoField = activator?.GetType().GetField("_activationInfo", InstanceMembers);
            if (activationInfoField is not null)
            {
                _ = TryReplaceOwnedEntries(activationInfoField, activator, static _ => true, out _);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the Razor page activator cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空模型表达式文本缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictModelExpressionCache(IServiceProvider services, ILogger? logger)
    {
        try
        {
            var provider = services.GetService<IModelExpressionProvider>();
            var expressionTextField = provider?.GetType().GetField("_expressionTextCache", InstanceMembers);
            if (expressionTextField is not null)
            {
                _ = TryReplaceOwnedEntries(expressionTextField, provider, static _ => true, out _);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the model expression text cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 剔除 TagHelper 缓存中的插件条目
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictTagHelperCache(AssemblyLoadContext loadContext, IServiceProvider services, ILogger? logger)
    {
        try
        {
            var factory = services.GetService<ITagHelperFactory>();
            var injectActionsField = factory?.GetType().GetField("_injectActions", InstanceMembers);
            if (injectActionsField is null)
            {
                return;
            }

            _ = TryReplaceOwnedEntries(
                injectActionsField,
                factory,
                key => key is Type tagHelperType
                    && ReferenceEquals(AssemblyLoadContext.GetLoadContext(tagHelperType.Assembly), loadContext),
                out _);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the TagHelper factory cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 剔除参数绑定方法缓存中插件条目
    /// </summary>
    /// <param name="context">缓存剔除上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictParameterBindingCache(FurionCacheEvictionContext context, ILogger? logger)
    {
        var loadContext = context.LoadContext;
        try
        {
            var cacheTypes = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly =>
                    assembly.GetType(FurionCacheAnchorTargets.ParameterBindingMethodCache, throwOnError: false))
                .Where(static type => type is not null)
                .Select(static type => type!)
                .Distinct()
                .ToArray();
            if (cacheTypes.Length == 0)
            {
                context.ReportMissingTarget(FurionCacheAnchorTargets.ParameterBindingMethodCache);
                return;
            }

            var removed = 0;
            foreach (var cacheType in cacheTypes)
            {
                var instance = ResolveParameterBindingInstance(cacheType);
                if (instance is null)
                {
                    continue;
                }

                foreach (var fieldName in new[]
                         {
                             "_stringMethodCallCache", "_bindAsyncMethodCallCache", "_constructorCache"
                         })
                {
                    var field = cacheType.GetField(fieldName, InstanceMembers);
                    if (field?.GetValue(instance) is not IDictionary dictionary)
                    {
                        continue;
                    }

                    removed += RemoveTypeKeyedEntriesOwnedBy(dictionary, field.FieldType, loadContext);
                }
            }

            logger?.LogDebug("Parameter binding cache eviction removed {Count} entry or entries.", removed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the parameter binding method cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空表达式编译器的插件静态缓存
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictCompiledExpressionCaches(AssemblyLoadContext loadContext, ILogger? logger)
    {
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
                logger?.LogWarning(
                    "The required MVC cache eviction target {TargetType} was not found; the removed plugin assembly may stay referenced until the process restarts.",
                    FurionCacheAnchorTargets.CachedExpressionCompiler);
                return;
            }

            var cleared = 0;
            var entries = 0;
            var closedTypes = 0;
            foreach (var assembly in loadContext.Assemblies)
            {
                foreach (var type in GetAccessibleTypes(assembly))
                {
                    if (type.IsGenericTypeDefinition || type.IsInterface)
                    {
                        continue;
                    }

                    foreach (var property in type.GetProperties(InstanceMembers))
                    {
                        foreach (var valueType in new[] { property.PropertyType, typeof(object) }.Distinct())
                        {
                            Type closedType;
                            try
                            {
                                closedType = compilerType.MakeGenericType(type, valueType);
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
                    }
                }
            }

            logger?.LogInformation(
                "Compiled expression cache eviction of context {ContextName} closed {ClosedTypes} type or types, cleared {ClearedTables} table or tables and removed {Entries} entry or entries.",
                loadContext.Name,
                closedTypes,
                cleared,
                entries);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the compiled expression cache failed; the removed plugin assembly may stay referenced until the process restarts.");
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

    /// <summary>
    /// 清空客户端校验器缓存
    /// </summary>
    /// <param name="context">缓存剔除上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictClientValidatorCache(FurionCacheEvictionContext context, ILogger? logger)
    {
        var services = context.Services;
        try
        {
            var cacheType = FindTypeByName(FurionCacheAnchorTargets.ClientValidatorCache);
            if (cacheType is null)
            {
                context.ReportMissingTarget(FurionCacheAnchorTargets.ClientValidatorCache);
                return;
            }

            if (services.GetService(cacheType) is not { } cache)
            {
                return;
            }

            var cleared = ClearConcurrentDictionaries(cache, s_instanceDictionaryFields);
            logger?.LogDebug("Client validator cache eviction cleared {Count} table(s).", cleared);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the client validator cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 清空对象校验器的校验器表
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictObjectValidatorCache(IServiceProvider services, ILogger? logger)
    {
        try
        {
            if (services.GetService<IObjectModelValidator>() is not { } validator)
            {
                return;
            }

            var cleared = 0;
            foreach (var field in GatherInstanceFields(validator.GetType()))
            {
                if (field.GetValue(validator) is { } value
                    && string.Equals(value.GetType().FullName, FurionCacheAnchorTargets.ValidatorCache,
                        StringComparison.Ordinal))
                {
                    cleared += ClearConcurrentDictionaries(value, s_instanceDictionaryFields);
                }
            }

            logger?.LogDebug("Object validator cache eviction cleared {Count} table(s).", cleared);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the object validator cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 解析参数绑定方法缓存的单例实例
    /// </summary>
    /// <param name="cacheType">缓存类型</param>
    /// <returns>单例实例，未就绪返回空</returns>
    private static object? ResolveParameterBindingInstance(Type cacheType)
    {
        foreach (var property in cacheType.GetProperties(StaticMembers))
        {
            if (string.Equals(property.Name, "NonThrowingInstance", StringComparison.Ordinal))
            {
                return property.GetValue(null);
            }
        }

        foreach (var fieldName in new[] { "_nonThrowingInstance", "_instance" })
        {
            var lazy = cacheType.GetField(fieldName, StaticMembers)?.GetValue(null);
            if (lazy?.GetType().GetProperty("Value")?.GetValue(lazy) is { } instance)
            {
                return instance;
            }
        }

        return null;
    }

    /// <summary>
    /// 剔除依赖注入调用点缓存中插件条目
    /// </summary>
    /// <remarks>
    /// 普通字典整体换新实例，读取方不会读到半清空的表。
    /// </remarks>
    /// <param name="services">服务提供器</param>
    /// <param name="context">缓存剔除上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictDependencyInjectionCallSiteCache(IServiceProvider services,
        FurionCacheEvictionContext context, ILogger? logger)
    {
        try
        {
            var loadContext = context.LoadContext;
            var rootProvider = ResolveRootServiceProvider(services);
            var callSiteFactory = rootProvider?.GetType().GetProperty("CallSiteFactory", InstanceMembers)
                                      ?.GetValue(rootProvider)
                                  ?? rootProvider?.GetType()
                                      .GetField("<CallSiteFactory>k__BackingField", InstanceMembers)
                                      ?.GetValue(rootProvider);
            if (callSiteFactory is null || rootProvider is null)
            {
                return;
            }

            var removed = ReplaceEntriesOwnedBy(callSiteFactory,
                ResolveDictionaryField(callSiteFactory, "_callSiteCache", "ServiceCallSite"), ServiceTypeOfCacheKey,
                loadContext);
            removed += ReplaceEntriesOwnedBy(callSiteFactory,
                ResolveDictionaryField(callSiteFactory, "_descriptorLookup", "ServiceDescriptor"),
                ServiceTypeOfIdentifier, loadContext);
            removed += ReplaceEntriesOwnedBy(rootProvider,
                ResolveDictionaryField(rootProvider, "_serviceAccessors", "Func"), ServiceTypeOfIdentifier,
                loadContext);
            var callSiteLocksField = ResolveDictionaryField(callSiteFactory, "_callSiteLocks", "Object");
            if (callSiteLocksField is not null)
            {
                if (TryReplaceOwnedEntries(
                        callSiteLocksField,
                        callSiteFactory,
                        key => ServiceTypeOfIdentifier(key) is { } lockServiceType && TypeReferencesContext(lockServiceType, loadContext),
                        out var lockRemoved))
                {
                    removed += lockRemoved;
                }
                else
                {
                    context.ReportFailure("dependency injection call site lock table could not be replaced safely");
                }
            }

            var validator = rootProvider.GetType().GetField("_callSiteValidator", InstanceMembers)
                ?.GetValue(rootProvider);
            if (validator is not null)
            {
                removed += ClearConcurrentDictionaries(validator, s_instanceDictionaryFields);
            }

            logger?.LogDebug("Dependency injection call site cache eviction removed {Count} entry or entries.",
                removed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Clearing the dependency injection call site cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 换新字典并剔除引用装载上下文的条目
    /// </summary>
    /// <remarks>
    /// 并发读取方不会读到半清空的字典。
    /// </remarks>
    /// <param name="host">字典字段所属对象</param>
    /// <param name="field">字典字段，未找到时为空</param>
    /// <param name="serviceTypeSelector">从键提取服务类型</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>剔除条目数，未替换时为零</returns>
    private static int ReplaceEntriesOwnedBy(object host, FieldInfo? field, Func<object, Type?> serviceTypeSelector,
        AssemblyLoadContext loadContext)
    {
        if (field?.GetValue(host) is not IDictionary current)
        {
            return 0;
        }

        IDictionary replacement;
        try
        {
            replacement = (IDictionary)Activator.CreateInstance(current.GetType())!;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return 0;
        }

        var removed = 0;
        foreach (DictionaryEntry entry in current)
        {
            if (serviceTypeSelector(entry.Key) is { } serviceType && TypeReferencesContext(serviceType, loadContext))
            {
                removed++;
                continue;
            }

            replacement[entry.Key] = entry.Value;
        }

        if (removed > 0)
        {
            field.SetValue(host, replacement);
        }

        return removed;
    }

    /// <summary>
    /// 按字段名或字典形状定位依赖注入内部字典
    /// </summary>
    /// <remarks>
    /// 字段改名不影响定位。
    /// </remarks>
    /// <param name="host">字段所属对象</param>
    /// <param name="preferredName">首选字段名</param>
    /// <param name="valueMarker">字典值类型名包含的标记</param>
    /// <returns>命中的字段，未找到时为空</returns>
    internal static FieldInfo? ResolveDictionaryField(object host, string preferredName, string valueMarker)
    {
        var preferred = host.GetType().GetField(preferredName, InstanceMembers);
        if (preferred is not null && typeof(IDictionary).IsAssignableFrom(preferred.FieldType))
        {
            return preferred;
        }

        foreach (var field in host.GetType().GetFields(InstanceMembers))
        {
            if (!field.FieldType.IsGenericType || !typeof(IDictionary).IsAssignableFrom(field.FieldType))
            {
                continue;
            }

            var arguments = field.FieldType.GetGenericArguments();
            if (arguments.Length == 2
                && arguments[0].Name.Contains("ServiceIdentifier", StringComparison.Ordinal)
                && arguments[1].Name.Contains(valueMarker, StringComparison.Ordinal))
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>
    /// 解析服务提供器所属的根容器
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <returns>根容器，无法解析时返回原提供器</returns>
    private static object? ResolveRootServiceProvider(IServiceProvider services)
    {
        object? current = services;
        if (current.GetType().Name != "ServiceProviderEngineScope")
        {
            return current;
        }

        return current.GetType().GetProperty("RootProvider", InstanceMembers)?.GetValue(current)
               ?? current.GetType().GetField("_rootProvider", InstanceMembers)?.GetValue(current)
               ?? current;
    }

    /// <summary>
    /// 判断类型是否引用指定装载上下文
    /// </summary>
    /// <remarks>
    /// 类型定义在上下文里算引用，泛型参数、数组与引用元素类型也计入。
    /// </remarks>
    /// <param name="type">待判定类型</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>引用这个上下文时为真</returns>
    internal static bool TypeReferencesContext(Type type, AssemblyLoadContext loadContext)
    {
        if (OwnedByContext(type, loadContext))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                if (TypeReferencesContext(argument, loadContext))
                {
                    return true;
                }
            }
        }

        if (type.IsArray || type.IsByRef)
        {
            return TypeReferencesContext(type.GetElementType()!, loadContext);
        }

        return false;
    }

    /// <summary>
    /// 从服务标识提取服务类型
    /// </summary>
    /// <param name="boxedIdentifier">装箱的服务标识</param>
    /// <returns>服务类型，取不到为空</returns>
    private static Type? ServiceTypeOfIdentifier(object boxedIdentifier)
    {
        return boxedIdentifier.GetType().GetField("<ServiceType>k__BackingField", InstanceMembers)
            ?.GetValue(boxedIdentifier) as Type;
    }

    /// <summary>
    /// 从调用点缓存键提取服务类型
    /// </summary>
    /// <param name="boxedKey">装箱的调用点缓存键</param>
    /// <returns>服务类型，取不到为空</returns>
    private static Type? ServiceTypeOfCacheKey(object boxedKey)
    {
        var identifier = boxedKey.GetType().GetField("<ServiceIdentifier>k__BackingField", InstanceMembers)
            ?.GetValue(boxedKey);
        return identifier is null ? null : ServiceTypeOfIdentifier(identifier);
    }
}
