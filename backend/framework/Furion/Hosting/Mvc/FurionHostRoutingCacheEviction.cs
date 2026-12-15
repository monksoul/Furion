// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Hosting.PlatformModules;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using System.Collections;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 清空插件卸载后的宿主路由缓存
/// </summary>
/// <remarks>
/// 清理宿主路由、端点与 MVC 缓存。
/// 插件端点数据源只失效快照，不清空端点列表。
/// 请求排空后执行，失败跳过并记录日志。
/// </remarks>
internal static class FurionHostRoutingCacheEviction
{
    /// <summary>
    /// 按弱键缓存类型的实例字段
    /// </summary>
    private static readonly ConditionalWeakTable<Type, FieldInfo[]> s_instanceFields = new();

    /// <summary>
    /// 对象图扫描上限
    /// </summary>
    private const int MaxScannedObjects = 100000;

    /// <summary>
    /// 单个集合展开上限
    /// </summary>
    private const int MaxCollectionItems = 64;

    /// <summary>
    /// 清空插件相关的宿主路由缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="pluginId">插件标识，空表示不按插件筛除端点</param>
    internal static void Evict(IServiceProvider services, string? pluginId)
    {
        ArgumentNullException.ThrowIfNull(services);
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(FurionHostRoutingCacheEviction).FullName!);
        var activity = services.GetService<FurionHostRequestActivity>();
        if (activity is null)
        {
            ClearHostRoutingCaches(services, pluginId);
            return;
        }

        try
        {
            if (!activity.RunExclusive(() => ClearHostRoutingCaches(services, pluginId)))
            {
                logger?.LogWarning("Host routing cache eviction for plugin {PluginId} was skipped because requests did not drain in time.", pluginId);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception, "Host routing cache eviction for plugin {PluginId} failed; uninstall continues.", pluginId);
        }
    }

    /// <summary>
    /// 清理宿主路由缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="pluginId">插件标识，空表示不按插件筛除端点</param>
    private static void ClearHostRoutingCaches(IServiceProvider services, string? pluginId = null)
    {
        foreach (var dataSource in services.GetServices<EndpointDataSource>())
        {
            if (dataSource is FurionPluginEndpointDataSource pluginEndpoints)
            {
                pluginEndpoints.InvalidateSnapshot();
                continue;
            }

            ClearEndpointDataSource(dataSource, pluginId);
        }

        ClearRootRoutingCaches(services);
        ClearMvcServiceCaches(services);
        ClearCollectibleServiceEntries(services);
        ClearMiddlewareRoutingCaches(services, pluginId);
    }

    /// <summary>
    /// 清空依赖注入中插件程序集的服务条目
    /// </summary>
    /// <param name="services">服务提供器</param>
    private static void ClearCollectibleServiceEntries(IServiceProvider services)
    {
        var roots = new List<object> { services };
        roots.AddRange(services.GetServices<EndpointDataSource>());

        Traverse(roots, maxDepth: 10, maxScanned: 50000, maxItemsPerCollection: 32, followDelegates: false,
            instance =>
            {
                if (instance.GetType().Name is "CallSiteFactory" or "ServiceProvider")
                {
                    ClearCollectibleDictionaryFields(instance);
                }

                return VisitResult.Continue;
            });
    }

    /// <summary>
    /// 清空对象里的插件服务条目
    /// </summary>
    /// <param name="instance">缓存宿主</param>
    private static void ClearCollectibleDictionaryFields(object instance)
    {
        foreach (var field in s_instanceFields.GetValue(instance.GetType(), static type => type.GetFields(InstanceMembers)))
        {
            if (field.GetValue(instance) is not IDictionary dictionary || !IsConcurrentDictionary(dictionary))
            {
                continue;
            }

            foreach (var key in dictionary.Keys.Cast<object>().ToArray())
            {
                var serviceType = key.GetType().GetProperty("ServiceType")?.GetValue(key) as Type;
                if (serviceType is not null && serviceType.Assembly.IsCollectible)
                {
                    dictionary.Remove(key);
                }
                else if (dictionary[key] is { } entry && entry.GetType().Assembly.IsCollectible)
                {
                    dictionary.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// 清空 MVC 动作调用器与模型元数据缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    private static void ClearMvcServiceCaches(IServiceProvider services)
    {
        ClearDictionaryFields(services.GetService<IActionInvokerFactory>(), 3);
        ClearDictionaryFields(services.GetService<IModelMetadataProvider>(), 3);
    }

    /// <summary>
    /// 清空对象图中的并发字典缓存
    /// </summary>
    /// <param name="root">根对象</param>
    /// <param name="maxDepth">最大深度</param>
    private static void ClearDictionaryFields(object? root, int maxDepth)
    {
        if (root is null)
        {
            return;
        }

        Traverse([root], maxDepth, MaxScannedObjects, 32, followDelegates: false,
            instance =>
            {
                foreach (var field in s_instanceFields.GetValue(instance.GetType(), static type => type.GetFields(InstanceMembers)))
                {
                    if (field.GetValue(instance) is IDictionary dictionary && IsConcurrentDictionary(dictionary))
                    {
                        dictionary.Clear();
                    }
                }

                return VisitResult.Continue;
            });
    }

    /// <summary>
    /// 清理宿主路由缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="pluginId">插件标识，空表示不按插件筛除端点</param>
    private static void ClearMiddlewareRoutingCaches(IServiceProvider services, string? pluginId = null)
    {
        try
        {
            var server = services.GetService<IServer>();
            if (server is null)
            {
                return;
            }

            object? middleware = null;
            Traverse([server], maxDepth: 16, maxScanned: MaxScannedObjects, maxItemsPerCollection: 64, followDelegates: true,
                instance =>
                {
                    if (instance.GetType().Name != "EndpointRoutingMiddleware")
                    {
                        return VisitResult.Continue;
                    }

                    middleware = instance;
                    return VisitResult.Stop;
                });

            if (middleware is null)
            {
                return;
            }

            if (GetFieldValue(middleware, "_endpointDataSource") is EndpointDataSource dataSource)
            {
                ClearEndpointDataSource(dataSource, pluginId);
            }

            if (GetFieldValue(middleware, "_initializationTask") is { } initializationTask)
            {
                DisposeRoutingCaches(initializationTask);
            }

            SetFieldValue(middleware, "_initializationTask", null);
            ClearRootRoutingCaches(services);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// 清空根服务提供器中的路由与链接缓存
    /// </summary>
    /// <param name="services">服务提供器</param>
    private static void ClearRootRoutingCaches(IServiceProvider services)
    {
        if (FindField(services.GetType(), "_disposables")?.GetValue(services) is not IEnumerable<object> disposables)
        {
            return;
        }

        var linkGenerator = services.GetService<LinkGenerator>();
        if (linkGenerator is not null)
        {
            ClearDataSourceDependentCaches(linkGenerator, 5);
        }

        foreach (var item in disposables)
        {
            if (item?.GetType().FullName is not { } ownerTypeName
                || (!ownerTypeName.Contains("DataSourceDependentMatcher", StringComparison.Ordinal)
                    && !ownerTypeName.Contains("RouteValuesAddressScheme", StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (var field in s_instanceFields.GetValue(item.GetType(), static type => type.GetFields(InstanceMembers)))
            {
                if (field.GetValue(item) is not { } value ||
                    value.GetType().FullName?.Contains("DataSourceDependentCache", StringComparison.Ordinal) != true)
                {
                    continue;
                }

                ClearDataSourceDependentCache(value);
            }
        }
    }

    /// <summary>
    /// 清空对象图中的数据源依赖缓存
    /// </summary>
    /// <param name="root">根对象</param>
    /// <param name="maxDepth">最大深度</param>
    private static void ClearDataSourceDependentCaches(object root, int maxDepth)
    {
        Traverse([root], maxDepth, MaxScannedObjects, 32, followDelegates: true,
            instance =>
            {
                if (instance.GetType().FullName?.Contains("DataSourceDependentCache", StringComparison.Ordinal) != true)
                {
                    return VisitResult.Continue;
                }

                ClearDataSourceDependentCache(instance);
                return VisitResult.SkipChildren;
            });
    }

    /// <summary>
    /// 清空一个数据源依赖缓存
    /// </summary>
    /// <param name="cache">缓存对象</param>
    private static void ClearDataSourceDependentCache(object cache)
    {
        var valueField = FindField(cache.GetType(), "_value");
        if (valueField?.GetValue(cache) is IDictionary dictionary)
        {
            dictionary.Clear();
        }
        else
        {
            valueField?.SetValue(cache, null);
        }

        FindField(cache.GetType(), "_initialized")?.SetValue(cache, false);
        (cache as IDisposable)?.Dispose();
    }

    /// <summary>
    /// 释放旧匹配器链上的缓存
    /// </summary>
    /// <param name="root">旧匹配任务</param>
    private static void DisposeRoutingCaches(object root)
    {
        Traverse([root], maxDepth: 6, maxScanned: MaxScannedObjects, maxItemsPerCollection: 32, followDelegates: true,
            instance =>
            {
                var typeName = instance.GetType().FullName;
                if (typeName is not null &&
                    (typeName.Contains("DataSourceDependentMatcher+Lifetime", StringComparison.Ordinal) ||
                     typeName.Contains("DataSourceDependentCache", StringComparison.Ordinal)) &&
                    instance is IDisposable disposable)
                {
                    try
                    {
                        disposable.Dispose();
                    }
                    catch (Exception)
                    {
                    }
                }

                return VisitResult.Continue;
            });
    }

    /// <summary>
    /// 清空端点数据源缓存
    /// </summary>
    /// <param name="dataSource">端点数据源</param>
    /// <param name="pluginId">插件标识，空表示不按插件筛除端点</param>
    private static void ClearEndpointDataSource(EndpointDataSource dataSource, string? pluginId = null)
    {
        if (dataSource is FurionPluginEndpointDataSource pluginEndpoints)
        {
            pluginEndpoints.InvalidateSnapshot();
            return;
        }

        var sync = FindField(dataSource.GetType(), "_lock")?.GetValue(dataSource);
        if (sync is not null)
        {
            Monitor.Enter(sync);
        }

        try
        {
            FindField(dataSource.GetType(), "_endpoints")?.SetValue(dataSource, null);

            var dataSourcesField = FindField(dataSource.GetType(), "_dataSources");
            if (dataSourcesField?.GetValue(dataSource) is not IEnumerable children)
            {
                return;
            }

            foreach (var child in children)
            {
                if (child?.GetType().Name is not ("ControllerActionEndpointDataSource" or "PageActionEndpointDataSource") || pluginId is null)
                {
                    continue;
                }

                var childEndpoints = FindField(child.GetType(), "_endpoints");
                if (childEndpoints?.GetValue(child) is not IList endpoints)
                {
                    continue;
                }

                for (var index = endpoints.Count - 1; index >= 0; index--)
                {
                    if (endpoints[index] is Endpoint endpoint &&
                        endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId == pluginId)
                    {
                        endpoints.RemoveAt(index);
                    }
                }
            }
        }
        finally
        {
            if (sync is not null)
            {
                Monitor.Exit(sync);
            }
        }
    }

    /// <summary>
    /// 沿基类链查找字段
    /// </summary>
    /// <param name="type">起始类型</param>
    /// <param name="name">字段名</param>
    /// <returns>字段，未找到时为空</returns>
    private static FieldInfo? FindField(Type? type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetField(name, InstanceMembers) is { } field)
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>
    /// 读取字段值
    /// </summary>
    /// <param name="instance">目标对象</param>
    /// <param name="name">字段名</param>
    /// <returns>字段值，未找到时为空</returns>
    private static object? GetFieldValue(object instance, string name) => FindField(instance.GetType(), name)?.GetValue(instance);

    /// <summary>
    /// 写入字段值
    /// </summary>
    /// <param name="instance">目标对象</param>
    /// <param name="name">字段名</param>
    /// <param name="value">字段值</param>
    private static void SetFieldValue(object instance, string name, object? value) => FindField(instance.GetType(), name)?.SetValue(instance, value);

    /// <summary>
    /// 判断是否为并发字典
    /// </summary>
    /// <param name="dictionary">字典</param>
    /// <returns>并发字典返回真</returns>
    private static bool IsConcurrentDictionary(IDictionary dictionary) =>
        dictionary.GetType().IsGenericType && dictionary.GetType().GetGenericTypeDefinition() == typeof(ConcurrentDictionary<,>);

    /// <summary>
    /// 遍历对象图
    /// </summary>
    /// <param name="roots">根对象</param>
    /// <param name="maxDepth">最大深度</param>
    /// <param name="maxScanned">最大扫描数</param>
    /// <param name="maxItemsPerCollection">单个集合展开上限</param>
    /// <param name="followDelegates">是否进入委托目标</param>
    /// <param name="visit">访问回调</param>
    private static void Traverse(IEnumerable<object> roots, int maxDepth, int maxScanned, int maxItemsPerCollection,
        bool followDelegates, Func<object, VisitResult> visit)
    {
        var queue = new Queue<(object Instance, int Depth)>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var root in roots)
        {
            queue.Enqueue((root, 0));
        }

        var scanned = 0;
        while (queue.Count > 0 && scanned++ < maxScanned)
        {
            var (instance, depth) = queue.Dequeue();
            if (!visited.Add(instance))
            {
                continue;
            }

            var decision = visit(instance);
            if (decision == VisitResult.Stop)
            {
                return;
            }

            if (decision == VisitResult.SkipChildren || depth >= maxDepth)
            {
                continue;
            }

            foreach (var field in s_instanceFields.GetValue(instance.GetType(), static type => type.GetFields(InstanceMembers)))
            {
                object? value;
                try
                {
                    value = field.GetValue(instance);
                }
                catch (Exception)
                {
                    continue;
                }

                if (value is null or string or Type || value.GetType().IsPrimitive)
                {
                    continue;
                }

                if (value is Delegate callback)
                {
                    if (followDelegates && callback.Target is not null)
                    {
                        queue.Enqueue((callback.Target, depth + 1));
                    }

                    continue;
                }

                if (value is IEnumerable enumerable)
                {
                    var count = 0;
                    foreach (var item in enumerable)
                    {
                        if (item is not null)
                        {
                            queue.Enqueue((item, depth + 1));
                        }

                        if (++count >= maxItemsPerCollection)
                        {
                            break;
                        }
                    }

                    continue;
                }

                queue.Enqueue((value, depth + 1));
            }
        }
    }

    /// <summary>
    /// 对象图访问结果
    /// </summary>
    private enum VisitResult
    {
        /// <summary>
        /// 继续遍历
        /// </summary>
        Continue,

        /// <summary>
        /// 跳过当前对象的字段
        /// </summary>
        SkipChildren,

        /// <summary>
        /// 停止遍历
        /// </summary>
        Stop
    }
}
