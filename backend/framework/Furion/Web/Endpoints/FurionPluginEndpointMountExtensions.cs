// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Web.Endpoints;

/// <summary>
/// 按插件挂载位置拼路由前缀的扩展方法
/// </summary>
/// <remarks>
/// 挂载槽位指插件端点挂在宿主根、管理控制台、固定进程槽或插件公开前缀下。
/// 前缀不含前导斜杠，根前端槽为空串。
/// </remarks>
internal static class FurionPluginEndpointMountExtensions
{
    /// <summary>
    /// 按清单拼出插件公开路由前缀体
    /// </summary>
    /// <remarks>
    /// 前端静态资源子路径不参与公开路由前缀。
    /// </remarks>
    /// <param name="manifest">插件清单</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>不含前导斜杠的前缀体，根前端槽为空串</returns>
    /// <exception cref="ArgumentNullException">清单为空时抛出</exception>
    internal static string GetPublicPrefixBody(this FurionPluginManifest manifest, string routePrefix)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return manifest.MountAt.GetPrefixBody(manifest.Id, routePrefix);
    }

    /// <summary>
    /// 按清单拼出插件前端静态资源前缀体
    /// </summary>
    /// <remarks>
    /// 只有插件槽追加前端基路径。
    /// </remarks>
    /// <param name="manifest">插件清单</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>不含前导斜杠的前端前缀体</returns>
    /// <exception cref="ArgumentNullException">清单为空时抛出</exception>
    internal static string GetFrontendPrefixBody(this FurionPluginManifest manifest, string routePrefix)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var body = manifest.GetPublicPrefixBody(routePrefix);
        var basePath = manifest.Frontend?.BasePath?.Trim('/');
        if (manifest.MountAt is not FurionPluginMountSlot.Plugin || string.IsNullOrEmpty(basePath))
        {
            return body;
        }

        return string.IsNullOrEmpty(body) ? basePath : body + "/" + basePath;
    }

    /// <summary>
    /// 按挂载槽位拼接路由前缀体
    /// </summary>
    /// <remarks>
    /// 根前端槽返回空前缀，管理控制台槽返回统一路由前缀。
    /// 固定进程槽与插件槽在统一前缀后追加各自段。
    /// </remarks>
    /// <param name="mount">挂载槽位</param>
    /// <param name="pluginId">归属插件标识，固定进程槽与插件槽使用</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>不含前导斜杠的前缀体，根前端槽为空串</returns>
    internal static string GetPrefixBody(this FurionPluginMountSlot mount, string pluginId, string routePrefix)
    {
        return mount switch
        {
            FurionPluginMountSlot.Root => string.Empty,
            FurionPluginMountSlot.Admin => routePrefix.TrimStart('/'),
            FurionPluginMountSlot.Fixed => routePrefix.TrimStart('/') + "/" + FurionDefaults.FixedProcessMountSegment + "/" + pluginId,
            _ => routePrefix.TrimStart('/') + "/" + pluginId,
        };
    }
}
