// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Hosting.Mvc.Views;
using Furion.Plugins.Loading;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;
using Microsoft.AspNetCore.Razor.Hosting;
using Microsoft.Extensions.Caching.Memory;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 把插件程序集登记为 MVC 应用部件
/// </summary>
/// <remarks>
/// 插件装载时加入，卸载时移除。
/// 部件含控制器或编译视图时通知 MVC 重建。
/// 登记按程序集实例去重，重复加入不生效。
/// </remarks>
internal static class FurionApplicationParts
{
    /// <summary>
    /// 按程序集实例登记的部件
    /// </summary>
    /// <remarks>
    /// 键是弱引用，程序集卸载后条目也消失。
    /// 同名程序集按实例各自登记，互不影响。
    /// </remarks>
    private static readonly ConditionalWeakTable<Assembly, List<ApplicationPart>> s_registeredParts = new();

    /// <summary>
    /// 应用部件增删锁
    /// </summary>
    /// <remarks>
    /// 应用部件列表不是线程安全的，增删必须串行。
    /// </remarks>
    private static readonly Lock s_partsLock = new();

    /// <summary>
    /// 加入插件程序集部件
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="assembly">插件程序集</param>
    /// <exception cref="ArgumentNullException">服务提供器或程序集为空时抛出</exception>
    public static void Add(IServiceProvider services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);
        var manager = services.GetService<ApplicationPartManager>();
        if (manager is null)
        {
            return;
        }

        lock (s_partsLock)
        {
            AddCore(services, manager, assembly);
        }
    }

    /// <summary>
    /// 在锁内加入插件程序集部件
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="manager">应用部件管理器</param>
    /// <param name="assembly">插件程序集</param>
    private static void AddCore(IServiceProvider services, ApplicationPartManager manager, Assembly assembly)
    {
        var changed = false;
        var registered = s_registeredParts.GetOrCreateValue(assembly);

        foreach (var existing in manager.ApplicationParts)
        {
            if (OwnsAssembly(existing, assembly) && !registered.Contains(existing))
            {
                registered.Add(existing);
            }
        }

        foreach (var part in CreateParts(assembly).Concat(GetPluginAssemblies(assembly).SelectMany(CreateParts)))
        {
            var known = registered.FirstOrDefault(known => PartKey(known) == PartKey(part));
            if (known is not null && manager.ApplicationParts.Contains(known))
            {
                continue;
            }

            if (known is not null)
            {
                registered.Remove(known);
            }

            registered.Add(part);
            if (manager.ApplicationParts.Contains(part))
            {
                continue;
            }

            manager.ApplicationParts.Add(part);
            changed = true;
        }

        if (changed)
        {
            if (NeedsMvcRefresh(services, assembly, registered))
            {
                ResetRazorAfterPartsChange(services);
                services.GetService<FurionActionDescriptorChangeProvider>()?.Notify();
            }
            else
            {
                if (!FurionApiSurfaceRefreshPolicy.TryInvalidateApiDescriptionCache(services))
                {
                    services.GetService<FurionActionDescriptorChangeProvider>()?.Notify();
                }
            }
        }
    }

    /// <summary>
    /// 移除插件程序集部件
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="assembly">插件程序集</param>
    /// <param name="pluginId">插件标识，默认空，空时不按插件筛除端点</param>
    /// <param name="hadPluginEndpoints">卸载前是否登记过插件端点，默认假</param>
    /// <param name="evictRouting">是否同时清理宿主路由缓存，默认真</param>
    /// <returns>移除的部件需要刷新 MVC 操作描述时返回真</returns>
    /// <exception cref="ArgumentNullException">服务提供器或程序集为空时抛出</exception>
    public static bool Remove(IServiceProvider services, Assembly assembly, string? pluginId = null, bool hadPluginEndpoints = false, bool evictRouting = true)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);
        var manager = services.GetService<ApplicationPartManager>();
        if (manager is null)
        {
            return false;
        }

        if (!s_registeredParts.TryGetValue(assembly, out _))
        {
            return false;
        }

        lock (s_partsLock)
        {
            return RemoveCore(services, manager, assembly, pluginId, hadPluginEndpoints, evictRouting);
        }
    }

    /// <summary>
    /// 在锁内移除插件程序集部件
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="manager">应用部件管理器</param>
    /// <param name="assembly">插件程序集</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="hadPluginEndpoints">卸载前是否登记过插件端点</param>
    /// <param name="evictRouting">是否同时清理宿主路由缓存</param>
    /// <returns>移除的部件需要刷新 MVC 操作描述时返回真</returns>
    private static bool RemoveCore(IServiceProvider services, ApplicationPartManager manager, Assembly assembly, string? pluginId, bool hadPluginEndpoints, bool evictRouting)
    {
        if (!s_registeredParts.TryGetValue(assembly, out var registered))
        {
            return false;
        }

        s_registeredParts.Remove(assembly);
        var pluginContext = AssemblyLoadContext.GetLoadContext(assembly) is FurionPluginLoadContext;
        var needsRoutingEviction = hadPluginEndpoints || NeedsRoutingCacheEviction(services, assembly);
        var changed = false;
        for (var i = manager.ApplicationParts.Count - 1; i >= 0; i--)
        {
            var current = manager.ApplicationParts[i];
            if (!registered.Contains(current) && (!pluginContext || !OwnsAssembly(current, assembly)))
            {
                continue;
            }

            manager.ApplicationParts.RemoveAt(i);
            changed = true;
        }

        if (changed)
        {
            var mvcRefreshed = NeedsMvcRefresh(services, assembly, registered);
            if (mvcRefreshed)
            {
                ResetRazorAfterPartsChange(services);
                services.GetService<FurionActionDescriptorChangeProvider>()?.Notify();
                AwaitActionDescriptorRefresh(services, assembly);
            }
            else
            {
                if (!FurionApiSurfaceRefreshPolicy.TryInvalidateApiDescriptionCache(services))
                {
                    services.GetService<FurionActionDescriptorChangeProvider>()?.Notify();
                }
            }

            if (needsRoutingEviction && evictRouting)
            {
                FurionHostRoutingCacheEviction.Evict(services, pluginId);
            }

            return mvcRefreshed;
        }

        return false;
    }

    /// <summary>
    /// 判断应用部件变化是否需要刷新 MVC 操作描述
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="assembly">插件入口程序集</param>
    /// <param name="registered">已登记的应用部件</param>
    /// <returns>需要刷新 MVC 操作描述时返回真</returns>
    private static bool NeedsMvcRefresh(IServiceProvider services, Assembly assembly, IReadOnlyList<ApplicationPart> registered)
    {
        if (services.GetService<IActionDescriptorCollectionProvider>() is null)
        {
            return true;
        }

        if (HasCompiledViews(assembly) || registered.Any(static part => part is CompiledRazorAssemblyPart or FurionPluginCompiledRazorPart))
        {
            return true;
        }

        return ContainsControllers(assembly);
    }

    /// <summary>
    /// 判断程序集是否包含控制器类型
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <returns>包含控制器或类型读取失败时返回真</returns>
    private static bool ContainsControllers(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException)
        {
            return true;
        }
        catch (FileNotFoundException)
        {
            return true;
        }

        var provider = new FurionControllerFeatureProvider();
        foreach (var type in types)
        {
            if (provider.IsControllerType(type.GetTypeInfo()))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断插件是否需要清理宿主路由缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="assembly">插件程序集</param>
    /// <returns>插件有控制器或预编译视图时返回真</returns>
    private static bool NeedsRoutingCacheEviction(IServiceProvider services, Assembly assembly)
    {
        if (HasCompiledViews(assembly))
        {
            return true;
        }

        return services.GetService<IActionDescriptorCollectionProvider>()?.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Any(descriptor => ReferenceEquals(descriptor.ControllerTypeInfo.Assembly, assembly)) == true;
    }

    /// <summary>
    /// 生成应用部件去重键
    /// </summary>
    /// <param name="part">应用部件</param>
    /// <returns>部件类型名与部件名组合键</returns>
    private static string PartKey(ApplicationPart part) => (part.GetType().FullName ?? part.GetType().Name) + "|" + part.Name;

    /// <summary>
    /// 判断应用部件是否由指定程序集实例提供
    /// </summary>
    /// <remarks>
    /// 同一插件装载上下文中的程序集算归属，不同上下文的同名程序集互不认领。
    /// </remarks>
    /// <param name="part">应用部件</param>
    /// <param name="assembly">程序集</param>
    /// <returns>部件归属这个程序集实例时返回真</returns>
    private static bool OwnsAssembly(ApplicationPart part, Assembly assembly)
    {
        var partAssembly = part switch
        {
            AssemblyPart assemblyPart => assemblyPart.Assembly,
            FurionPluginCompiledRazorPart pluginPart => pluginPart.SourceAssembly,
            CompiledRazorAssemblyPart razorPart => razorPart.Assembly,
            _ => null
        };
        if (ReferenceEquals(partAssembly, assembly))
        {
            return true;
        }

        if (partAssembly is null)
        {
            return false;
        }

        var context = AssemblyLoadContext.GetLoadContext(assembly);
        return context is FurionPluginLoadContext
            && ReferenceEquals(AssemblyLoadContext.GetLoadContext(partAssembly), context);
    }

    /// <summary>
    /// 创建插件程序集对应的全部应用部件
    /// </summary>
    /// <remarks>
    /// 含预编译视图时另登记 Razor 编译部件，各插件视图互不影响。
    /// </remarks>
    /// <param name="assembly">插件程序集</param>
    /// <returns>应用部件集合，无预编译视图时只含主程序集部件</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    internal static IReadOnlyList<ApplicationPart> CreateParts(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var parts = new List<ApplicationPart> { new AssemblyPart(assembly) };
        if (HasCompiledViews(assembly))
        {
            parts.Add(CreateRazorPart(assembly));
        }

        return parts;
    }

    /// <summary>
    /// 枚举插件内带预编译视图的程序集
    /// </summary>
    /// <remarks>
    /// 只返回已随插件装载的程序集，不主动加载依赖。
    /// </remarks>
    /// <param name="entryAssembly">插件入口程序集</param>
    /// <returns>关联程序集</returns>
    private static IEnumerable<Assembly> GetPluginAssemblies(Assembly entryAssembly)
    {
        if (AssemblyLoadContext.GetLoadContext(entryAssembly) is not FurionPluginLoadContext loadContext)
        {
            yield break;
        }

        foreach (var candidate in loadContext.Assemblies)
        {
            if (!ReferenceEquals(candidate, entryAssembly) && HasCompiledViews(candidate))
            {
                yield return candidate;
            }
        }
    }

    /// <summary>
    /// 按程序集归属创建 Razor 编译部件
    /// </summary>
    /// <param name="assembly">插件程序集</param>
    /// <returns>Razor 编译部件</returns>
    private static ApplicationPart CreateRazorPart(Assembly assembly)
    {
        if (AssemblyLoadContext.GetLoadContext(assembly) is FurionPluginLoadContext { PluginId: { Length: > 0 } pluginId })
        {
            return new FurionPluginCompiledRazorPart(assembly, pluginId);
        }

        return new CompiledRazorAssemblyPart(assembly);
    }

    /// <summary>
    /// 部件变更后重置 Razor 视图编译器
    /// </summary>
    /// <remarks>
    /// 反射目标随版本可能不存在，取不到时跳过。
    /// 清理异常只告警，视图可能要到进程重启才生效。
    /// </remarks>
    /// <param name="services">服务提供器</param>
    private static void ResetRazorAfterPartsChange(IServiceProvider services)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.Mvc);
        try
        {
            var compilerProvider = services.GetService<IViewCompilerProvider>();
            var compiler = compilerProvider?.GetType().GetField("_compiler", InstanceMembers)?.GetValue(compilerProvider);
            if (compiler is not null)
            {
                var clearCache = compiler.GetType().GetMethod("ClearCache", InstanceMembers);
                if (clearCache is not null)
                {
                    clearCache.Invoke(compiler, null);
                }
                else
                {
                    compiler.GetType().GetField("_compiledViews", InstanceMembers)?.SetValue(compiler, null);
                }
            }

            var viewEngine = services.GetService<IRazorViewEngine>();
            var lookupCache = viewEngine?.GetType().GetProperty("ViewLookupCache", InstanceMembers)?.GetValue(viewEngine) as MemoryCache;
            lookupCache?.Clear();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception, "Resetting the Razor view compiler after a plugin parts change failed; views may not take effect until the process restarts.");
        }
    }

    /// <summary>
    /// 检查操作描述是否还引用被移除的程序集
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="assembly">被移除的程序集</param>
    private static void AwaitActionDescriptorRefresh(IServiceProvider services, Assembly assembly)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.Mvc);
        try
        {
            var provider = services.GetService<IActionDescriptorCollectionProvider>();
            if (provider is null)
            {
                return;
            }

            var descriptors = provider.ActionDescriptors.Items;
            if (!descriptors.OfType<ControllerActionDescriptor>().Any(descriptor => ReferenceEquals(descriptor.ControllerTypeInfo.Assembly, assembly)))
            {
                return;
            }

            logger?.LogDebug("Action descriptors of the removed plugin assembly '{Assembly}' are still visible after the forced rebuild; the routing cache invalidates on the next request.", assembly.GetName().Name);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception, "Refreshing action descriptors after removing plugin assembly '{Assembly}' failed; the routing cache invalidates on the next request.", assembly.GetName().Name);
        }
    }

    /// <summary>
    /// 判断程序集是否含预编译 Razor 视图
    /// </summary>
    /// <param name="assembly">插件程序集</param>
    /// <returns>程序集带 Razor 编译项特性时为真</returns>
    private static bool HasCompiledViews(Assembly assembly) =>
        assembly.GetCustomAttributes(typeof(RazorCompiledItemAttribute), inherit: false).Length > 0;
}
