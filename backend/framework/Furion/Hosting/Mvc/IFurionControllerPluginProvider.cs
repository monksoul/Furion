// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 解析控制器程序集所属插件的信息
/// </summary>
/// <remarks>
/// 实现不得缓存程序集或装载上下文，否则插件卸载后无法回收。
/// </remarks>
internal interface IFurionControllerPluginProvider
{
    /// <summary>
    /// 解析控制器程序集归属的插件标识
    /// </summary>
    /// <param name="assembly">控制器程序集</param>
    /// <param name="pluginId">归属插件标识，无归属时为空</param>
    /// <returns>控制器属于某插件时为真</returns>
    bool TryGetPluginId(Assembly assembly, out string? pluginId);

    /// <summary>
    /// 解析控制器程序集所属插件的端点挂载槽位
    /// </summary>
    /// <param name="assembly">控制器程序集</param>
    /// <param name="mount">端点挂载槽位，无归属时为普通插件槽</param>
    /// <returns>控制器属于某插件时为真</returns>
    bool TryGetPluginMount(Assembly assembly, out FurionPluginMountSlot mount)
    {
        mount = FurionPluginMountSlot.Plugin;
        return false;
    }

    /// <summary>
    /// 解析控制器程序集所属插件的统一路由前缀
    /// </summary>
    /// <param name="assembly">控制器程序集</param>
    /// <param name="routePrefix">统一路由前缀，无归属时为默认值</param>
    /// <returns>控制器属于某插件时为真</returns>
    bool TryGetPluginRoutePrefix(Assembly assembly, out string routePrefix)
    {
        routePrefix = FurionDefaults.RoutePrefix;
        return false;
    }
}
