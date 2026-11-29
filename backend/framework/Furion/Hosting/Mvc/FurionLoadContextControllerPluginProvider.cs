// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 按程序集所在装载上下文解析控制器归属插件
/// </summary>
/// <remarks>
/// 非插件程序集没有归属，解析返回假。
/// 不保留程序集与装载上下文引用，插件卸载后可回收。
/// </remarks>
internal sealed class FurionLoadContextControllerPluginProvider : IFurionControllerPluginProvider
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">程序集为空时抛出</exception>
    public bool TryGetPluginId(Assembly assembly, out string? pluginId)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (AssemblyLoadContext.GetLoadContext(assembly) is FurionPluginLoadContext loadContext && !string.IsNullOrWhiteSpace(loadContext.PluginId))
        {
            pluginId = loadContext.PluginId;
            return true;
        }

        pluginId = null;
        return false;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">程序集为空时抛出</exception>
    public bool TryGetPluginRoutePrefix(Assembly assembly, out string routePrefix)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (AssemblyLoadContext.GetLoadContext(assembly) is FurionPluginLoadContext loadContext
            && !string.IsNullOrWhiteSpace(loadContext.RoutePrefix))
        {
            routePrefix = loadContext.RoutePrefix;
            return true;
        }

        routePrefix = FurionDefaults.RoutePrefix;
        return false;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">程序集为空时抛出</exception>
    public bool TryGetPluginMount(Assembly assembly, out FurionPluginMountSlot mount)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (AssemblyLoadContext.GetLoadContext(assembly) is FurionPluginLoadContext loadContext)
        {
            mount = loadContext.Mount;
            return true;
        }

        mount = FurionPluginMountSlot.Plugin;
        return false;
    }
}
