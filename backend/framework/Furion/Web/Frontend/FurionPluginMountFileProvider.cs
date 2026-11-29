// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Storage;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件前端文件提供器
/// </summary>
/// <remarks>
/// 访问地址形如 /furion/{插件标识}/{基路径}，空子路径转管理控制台提供器。
/// 不带扩展名的缺失路径回退入口页，带扩展名的缺失文件返回 404。
/// 插件禁用或卸载后目录立即不可访问，未声明前端的插件按 wwwroot 约定挂载。
/// </remarks>
internal sealed class FurionPluginMountFileProvider : IFileProvider
{
    /// <summary>
    /// 约定静态资源目录名
    /// </summary>
    private const string ConventionWwwRoot = "wwwroot";

    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 按插件标识缓存的物理根
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionPluginFrontendRoot> _roots = new(StringComparer.Ordinal);

    /// <summary>
    /// 物理根创建与替换锁
    /// </summary>
    /// <remarks>
    /// 同一插件并发首次访问只创建一个物理根。
    /// </remarks>
    private readonly Lock _rootsSync = new();

    /// <summary>
    /// 管理控制台文件提供器
    /// </summary>
    private readonly FurionAdminMountFileProvider _admin;

    /// <summary>
    /// 已卸载插件标识，重装或启用后移除
    /// </summary>
    /// <remarks>
    /// 已卸载插件的单段根路径不回退到管理控制台入口页。
    /// </remarks>
    private readonly ConcurrentDictionary<string, byte> _uninstalled = new(StringComparer.Ordinal);

    /// <summary>
    /// 初始化插件前端文件提供器
    /// </summary>
    /// <remarks>
    /// 禁用或卸载后立即清除对应插件的根缓存。
    /// 卸载插件记入已卸载集合，重装或启用后移除。
    /// </remarks>
    /// <param name="registry">插件注册中心</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="admin">管理控制台文件提供器</param>
    /// <exception cref="ArgumentNullException">注册中心、事件总线或控制台提供器为空时抛出</exception>
    public FurionPluginMountFileProvider(IFurionPluginRegistry registry, IFurionEventBus eventBus,
        FurionAdminMountFileProvider admin)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(admin);
        _registry = registry;
        _admin = admin;
        FurionPluginReleasePath.Subscribe(eventBus, (pluginId, _) =>
        {
            Evict(pluginId);
            return Task.CompletedTask;
        });
        FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, (e, cancellationToken) =>
        {
            _uninstalled[e.PluginId] = 0;
            return Task.CompletedTask;
        }, FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginInstalledEvent>(eventBus, (e, cancellationToken) =>
        {
            _uninstalled.TryRemove(e.PluginId, out _);
            return Task.CompletedTask;
        }, FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginEnabledEvent>(eventBus, (e, cancellationToken) =>
        {
            _uninstalled.TryRemove(e.PluginId, out _);
            return Task.CompletedTask;
        }, FurionDefaults.BrainId);
    }

    /// <summary>
    /// 当前缓存的根数量
    /// </summary>
    internal int CachedRootCount => _roots.Count;

    /// <summary>
    /// 驱逐归属插件的根缓存
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Evict(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (_roots.TryRemove(pluginId, out var root))
        {
            root.Dispose();
        }
    }

    /// <inheritdoc />
    public IFileInfo GetFileInfo(string subpath)
    {
        if (FurionPluginPaths.IsRootRequest(subpath))
        {
            return _admin.GetFileInfo(subpath);
        }

        if (!TryParse(subpath, out var pluginId, out var relativePath) || _uninstalled.ContainsKey(pluginId))
        {
            return new NotFoundFileInfo(subpath);
        }

        if (!IsNormalPlugin(pluginId))
        {
            return _registry.FindActive(pluginId) is null
                ? _admin.GetFileInfo(subpath)
                : new NotFoundFileInfo(subpath);
        }

        var root = ResolveRoot(pluginId);
        if (root is null || !StripBasePath(root, ref relativePath) || !FurionPluginPaths.IsSafeAssetPath(relativePath) || FurionFrontendAssetPolicy.IsDeniedAssetPath(relativePath))
        {
            return new NotFoundFileInfo(subpath);
        }

        try
        {
            var fileInfo = root.Provider.GetFileInfo(relativePath);
            return !fileInfo.Exists && IsFrontendRoute(relativePath, root)
                ? root.Provider.GetFileInfo(root.Entry)
                : fileInfo;
        }
        catch (ObjectDisposedException)
        {
            return new NotFoundFileInfo(subpath);
        }
    }

    /// <inheritdoc />
    public IDirectoryContents GetDirectoryContents(string subpath)
    {
        if (FurionPluginPaths.IsRootRequest(subpath))
        {
            return _admin.GetDirectoryContents(subpath);
        }

        if (!TryParse(subpath, out var pluginId, out var relativePath) || _uninstalled.ContainsKey(pluginId))
        {
            return NotFoundDirectoryContents.Singleton;
        }

        if (!IsNormalPlugin(pluginId))
        {
            return _registry.FindActive(pluginId) is null
                ? _admin.GetDirectoryContents(subpath)
                : NotFoundDirectoryContents.Singleton;
        }

        var root = ResolveRoot(pluginId);
        if (root is null || !StripBasePath(root, ref relativePath) || !FurionPluginPaths.IsSafeAssetPath(relativePath) || FurionFrontendAssetPolicy.IsDeniedAssetPath(relativePath))
        {
            return NotFoundDirectoryContents.Singleton;
        }

        try
        {
            return root.Provider.GetDirectoryContents(relativePath);
        }
        catch (ObjectDisposedException)
        {
            return NotFoundDirectoryContents.Singleton;
        }
    }

    /// <inheritdoc />
    public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

    /// <summary>
    /// 判断首段是否普通插件
    /// </summary>
    /// <remarks>
    /// 普通插件既不是根前端也不是管理控制台。
    /// </remarks>
    /// <param name="pluginId">首段插件标识</param>
    /// <returns>是否普通插件</returns>
    private bool IsNormalPlugin(string pluginId)
    {
        var record = _registry.FindActive(pluginId);
        return record?.Manifest.MountAt is FurionPluginMountSlot.Plugin;
    }

    /// <summary>
    /// 解析插件前端物理根
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>物理根，插件不可用或前端目录缺失时为空</returns>
    private FurionPluginFrontendRoot? ResolveRoot(string pluginId)
    {
        var record = _registry.FindActive(pluginId);
        if (record is null || record.State is FurionPluginState.Disabled ||
            record.Manifest.MountAt is not FurionPluginMountSlot.Plugin)
        {
            Evict(pluginId);
            return null;
        }

        var frontend = record.Manifest.Frontend;
        string frontendPath;
        string entry;
        string? basePath;
        if (frontend is not null)
        {
            frontendPath = frontend.Path;
            entry = frontend.Entry;
            basePath = frontend.BasePath;
        }
        else if (Directory.Exists(Path.Combine(record.InstallPath, ConventionWwwRoot)))
        {
            frontendPath = ConventionWwwRoot;
            entry = string.Empty;
            basePath = null;
        }
        else
        {
            Evict(pluginId);
            return null;
        }

        if (!Directory.Exists(Path.Combine(record.InstallPath, frontendPath)))
        {
            Evict(pluginId);
            return null;
        }

        FurionPluginFrontendRoot? created;
        FurionPluginFrontendRoot? stale;
        lock (_rootsSync)
        {
            if (_roots.TryGetValue(pluginId, out var existing)
                && existing.FrontendPath == frontendPath
                && existing.Entry == entry
                && existing.BasePath == basePath)
            {
                if (!existing.IsDisposed)
                {
                    return existing;
                }

                _roots.TryRemove(pluginId, out stale);
            }

            if (!FurionPluginFrontendRoot.TryCreate(record.InstallPath, frontendPath, entry, basePath, out created))
            {
                _roots.TryRemove(pluginId, out stale);
            }
            else
            {
                _roots.TryGetValue(pluginId, out stale);
                _roots[pluginId] = created;
            }
        }

        stale?.Dispose();
        return created;
    }

    /// <summary>
    /// 按声明基路径剥离请求前缀段
    /// </summary>
    /// <remarks>
    /// 无尾斜杠的基路径目录请求视为前端根。
    /// </remarks>
    /// <param name="root">插件前端物理根</param>
    /// <param name="relativePath">相对路径，剥离后原地更新</param>
    /// <returns>请求是否落在声明的基路径之内</returns>
    private static bool StripBasePath(FurionPluginFrontendRoot root, ref string relativePath)
    {
        if (root.BasePath is not { Length: > 0 } basePath)
        {
            return true;
        }

        if (string.Equals(relativePath, basePath.TrimEnd('/'), StringComparison.Ordinal))
        {
            relativePath = string.Empty;
            return true;
        }

        if (relativePath.Length == 0)
        {
            return false;
        }

        var prefix = basePath.TrimEnd('/') + "/";
        if (!relativePath.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        relativePath = relativePath[prefix.Length..];
        return true;
    }

    /// <summary>
    /// 判断子路径是否前端路由深链接
    /// </summary>
    /// <param name="relativePath">相对路径</param>
    /// <param name="root">插件前端物理根</param>
    /// <returns>是否按入口页回退</returns>
    private static bool IsFrontendRoute(string relativePath, FurionPluginFrontendRoot root)
    {
        return relativePath.Length > 0
               && Path.GetExtension(relativePath).Length == 0
               && FurionPluginPaths.IsSafeRelativePath(root.Entry)
               && root.Provider.GetFileInfo(root.Entry).Exists;
    }

    /// <summary>
    /// 解析前端资源子路径
    /// </summary>
    /// <param name="subpath">子路径</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="relativePath">相对路径，只有插件标识段时为空</param>
    /// <returns>路径是否带有插件标识段</returns>
    private static bool TryParse(string subpath, out string pluginId, out string relativePath)
    {
        pluginId = string.Empty;
        relativePath = string.Empty;
        var segments = subpath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 1)
        {
            return false;
        }

        pluginId = segments[0];
        relativePath = segments.Length == 1 ? string.Empty : string.Join('/', segments.Skip(1));
        return true;
    }
}
