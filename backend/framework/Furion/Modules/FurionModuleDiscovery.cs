// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Modules;

/// <summary>
/// 从已加载程序集里找出模块实现
/// </summary>
/// <remarks>
/// 扫描平台程序集、入口程序集与配置追加的程序集。
/// 只扫描已经加载进进程的程序集，不会主动加载。
/// 配置追加的程序集未加载时记警告并跳过。
/// </remarks>
internal static class FurionModuleDiscovery
{
    /// <summary>
    /// 发现模块描述符
    /// </summary>
    /// <param name="platformAssembly">平台程序集，恒扫描</param>
    /// <param name="entryAssembly">入口程序集，缺失时为空</param>
    /// <param name="configuredAssemblies">配置节追加的程序集名清单</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>按发现顺序排列的模块描述符</returns>
    public static IReadOnlyList<FurionModuleDescriptor> Discover(Assembly platformAssembly, Assembly? entryAssembly, IReadOnlyList<string> configuredAssemblies, ILogger logger)
    {
        var descriptors = new List<FurionModuleDescriptor>();
        var scanned = new HashSet<Assembly>(ReferenceEqualityComparer.Instance) { platformAssembly };
        Collect(platformAssembly, null, FurionModuleSource.Platform, descriptors);
        if (entryAssembly is not null && scanned.Add(entryAssembly))
        {
            Collect(entryAssembly, null, FurionModuleSource.Host, descriptors);
        }

        foreach (var configured in configuredAssemblies)
        {
            var assembly = ResolveLoadedAssembly(configured);
            if (assembly is null)
            {
                logger.LogWarning("Module assembly '{Assembly}' is not loaded in this process and is skipped without loading it.", configured);
                continue;
            }

            if (!scanned.Add(assembly))
            {
                continue;
            }

            Collect(assembly, null, FurionModuleSource.Host, descriptors);
        }

        return descriptors;
    }

    /// <summary>
    /// 发现单个插件程序集内的模块描述符
    /// </summary>
    /// <param name="pluginAssembly">插件入口程序集</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件内模块描述符，按发现顺序排列</returns>
    /// <exception cref="ArgumentNullException">插件程序集或插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static IReadOnlyList<FurionModuleDescriptor> DiscoverInPlugin(Assembly pluginAssembly, string pluginId)
    {
        ArgumentNullException.ThrowIfNull(pluginAssembly);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var descriptors = new List<FurionModuleDescriptor>();
        Collect(pluginAssembly, pluginId, FurionModuleSource.Plugin, descriptors);
        return descriptors;
    }

    /// <summary>
    /// 在已装载程序集里按简单名解析程序集
    /// </summary>
    /// <param name="simpleName">程序集简单名</param>
    /// <returns>程序集，未装载时为空</returns>
    public static Assembly? ResolveLoadedAssembly(string simpleName)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (string.Equals(assembly.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
            {
                return assembly;
            }
        }

        return null;
    }

    /// <summary>
    /// 收集程序集内的模块描述符
    /// </summary>
    /// <param name="assembly">待扫描程序集</param>
    /// <param name="pluginId">插件标识，宿主程序集为空</param>
    /// <param name="source">来源</param>
    /// <param name="descriptors">描述符收集容器</param>
    private static void Collect(Assembly assembly, string? pluginId, FurionModuleSource source, List<FurionModuleDescriptor> descriptors)
    {
        foreach (var type in FurionCacheReflection.GetAccessibleTypes(assembly))
        {
            if (!typeof(IFurionModule).IsAssignableFrom(type) || !type.IsClass || type.IsAbstract || type.ContainsGenericParameters)
            {
                continue;
            }

            descriptors.Add(new FurionModuleDescriptor(type, pluginId, source, type.GetCustomAttribute<FurionModuleAttribute>(inherit: false)));
        }
    }
}
