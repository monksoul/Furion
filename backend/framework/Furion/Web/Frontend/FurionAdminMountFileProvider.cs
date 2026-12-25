// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Web.Frontend;

/// <summary>
/// 管理控制台前端文件提供器
/// </summary>
/// <remarks>
/// 把活跃管理控制台插件的前端目录挂到统一路由前缀根地址。
/// 没有活跃控制台时交回后续管道，插件禁用或卸载后文件立即不可访问。
/// 根路径与未知扩展名的单段缺失路径回退入口页，其余缺失路径返回未找到。
/// </remarks>
internal sealed class FurionAdminMountFileProvider : IFileProvider
{
    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 控制台物理根缓存
    /// </summary>
    private readonly FurionSingleSlotRootCache _rootCache = new();

    /// <summary>
    /// 初始化管理控制台文件提供器
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="eventBus">事件总线</param>
    /// <exception cref="ArgumentNullException">注册中心或事件总线为空时抛出</exception>
    public FurionAdminMountFileProvider(IFurionPluginRegistry registry, IFurionEventBus eventBus)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(eventBus);
        _registry = registry;
        FurionPluginReleasePath.Subscribe(eventBus, (pluginId, _) =>
        {
            _rootCache.Evict(pluginId);
            return Task.CompletedTask;
        });
    }

    /// <inheritdoc />
    public IFileInfo GetFileInfo(string subpath)
    {
        var root = _rootCache.Resolve(_registry.FindActiveAdminMount());
        if (root is null)
        {
            return new NotFoundFileInfo(subpath);
        }

        if (FurionPluginPaths.IsRootRequest(subpath))
        {
            return IsFrontendRoute(string.Empty, root)
                ? root.Provider.GetFileInfo(root.Entry)
                : new NotFoundFileInfo(subpath);
        }

        var relativePath = subpath.TrimStart('/');
        if (relativePath.EndsWith('/') || relativePath.EndsWith('\\'))
        {
            return new NotFoundFileInfo(subpath);
        }

        if (!FurionFrontendAssetPolicy.IsServableAssetPath(relativePath))
        {
            return new NotFoundFileInfo(subpath);
        }

        var fileInfo = root.Provider.GetFileInfo(relativePath);
        return !fileInfo.Exists && IsFrontendRoute(relativePath, root)
            ? root.Provider.GetFileInfo(root.Entry)
            : fileInfo;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">子路径为空时抛出</exception>
    public IDirectoryContents GetDirectoryContents(string subpath)
    {
        ArgumentNullException.ThrowIfNull(subpath);
        var relativePath = subpath.TrimStart('/');
        var root = _rootCache.Resolve(_registry.FindActiveAdminMount());
        if (root is null || !FurionFrontendAssetPolicy.IsServableAssetPath(relativePath))
        {
            return NotFoundDirectoryContents.Singleton;
        }

        return root.Provider.GetDirectoryContents(relativePath);
    }

    /// <inheritdoc />
    public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

    /// <summary>
    /// 判断子路径是否控制台前端路由
    /// </summary>
    /// <remarks>
    /// 只对根路径或单段未知扩展名的缺失路径回退。
    /// 入口文件必须安全且存在。
    /// </remarks>
    /// <param name="relativePath">相对路径</param>
    /// <param name="root">控制台物理根</param>
    /// <returns>是否按入口页回退</returns>
    private static bool IsFrontendRoute(string relativePath, FurionPluginFrontendRoot root)
    {
        return relativePath.IndexOf('/') < 0
               && (relativePath.Length == 0 || FurionFrontendAssetPolicy.IsFrontendRoutePath(relativePath))
               && root.HasEntryFile();
    }
}
