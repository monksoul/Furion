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
/// 未知扩展名的缺失路径回退入口页，已知静态资源扩展名的缺失文件返回 404。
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
        FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, (e, _) =>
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
        var resolution = ResolveAsset(subpath, out var root, out var relativePath);
        if (resolution is AssetResolution.Admin)
        {
            return _admin.GetFileInfo(subpath);
        }

        if (resolution is AssetResolution.NotFound || root is null)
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
        var resolution = ResolveAsset(subpath, out var root, out var relativePath);
        if (resolution is AssetResolution.Admin)
        {
            return _admin.GetDirectoryContents(subpath);
        }

        if (resolution is AssetResolution.NotFound || root is null)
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
    /// 解析请求归属的前端物理根与相对路径
    /// </summary>
    /// <param name="subpath">子路径</param>
    /// <param name="root">普通插件槽物理根，未归属时为空</param>
    /// <param name="relativePath">去掉插件标识与基路径后的相对路径</param>
    /// <returns>请求归属结果</returns>
    private AssetResolution ResolveAsset(string subpath, out FurionPluginFrontendRoot? root, out string relativePath)
    {
        root = null;
        relativePath = string.Empty;
        if (FurionPluginPaths.IsRootRequest(subpath))
        {
            return AssetResolution.Admin;
        }

        if (!TryParse(subpath, out var pluginId, out relativePath) || _uninstalled.ContainsKey(pluginId))
        {
            return AssetResolution.NotFound;
        }

        var record = _registry.FindActive(pluginId);
        if (record is null)
        {
            return AssetResolution.Admin;
        }

        if (record.Manifest.MountAt is not FurionPluginMountSlot.Plugin)
        {
            return AssetResolution.NotFound;
        }

        root = ResolveRoot(record);
        if (root is null
            || !StripBasePath(root, ref relativePath)
            || !FurionFrontendAssetPolicy.IsServableAssetPath(relativePath))
        {
            root = null;
            return AssetResolution.NotFound;
        }

        return AssetResolution.Plugin;
    }

    /// <summary>
    /// 解析插件前端物理根
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <returns>物理根，插件不可用或未缓存且前端目录缺失时为空</returns>
    private FurionPluginFrontendRoot? ResolveRoot(FurionPluginRecord record)
    {
        var pluginId = record.PluginId;
        if (record.State is FurionPluginState.Disabled ||
            record.Manifest.MountAt is not FurionPluginMountSlot.Plugin)
        {
            Evict(pluginId);
            return null;
        }

        var frontend = record.Manifest.Frontend;
        var frontendPath = frontend?.Path ?? ConventionWwwRoot;
        var entry = frontend?.Entry ?? string.Empty;
        var basePath = frontend?.BasePath;
        if (_roots.TryGetValue(pluginId, out var cached) && MatchesRoot(cached, frontendPath, entry, basePath))
        {
            return cached;
        }

        FurionPluginFrontendRoot? created = null;
        FurionPluginFrontendRoot? stale = null;
        lock (_rootsSync)
        {
            if (_roots.TryGetValue(pluginId, out var existing) && MatchesRoot(existing, frontendPath, entry, basePath))
            {
                return existing;
            }

            if (Directory.Exists(Path.Combine(record.InstallPath, frontendPath))
                && FurionPluginFrontendRoot.TryCreate(record.InstallPath, frontendPath, entry, basePath, out created))
            {
                _roots.TryGetValue(pluginId, out stale);
                _roots[pluginId] = created;
            }
            else
            {
                created = null;
                _roots.TryRemove(pluginId, out stale);
            }
        }

        stale?.Dispose();
        return created;
    }

    /// <summary>
    /// 判断缓存的物理根是否匹配当前前端配置
    /// </summary>
    /// <param name="root">缓存的物理根</param>
    /// <param name="frontendPath">资源目录</param>
    /// <param name="entry">入口文件</param>
    /// <param name="basePath">前端静态资源子路径</param>
    /// <returns>匹配且未释放时返回真</returns>
    private static bool MatchesRoot(FurionPluginFrontendRoot root, string frontendPath, string entry, string? basePath) =>
        !root.IsDisposed
        && root.FrontendPath == frontendPath
        && root.Entry == entry
        && root.BasePath == basePath;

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
        return FurionFrontendAssetPolicy.IsFrontendRoutePath(relativePath)
               && root.HasEntryFile();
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
        var span = subpath.AsSpan();
        var start = 0;
        while (start < span.Length && span[start] == '/')
        {
            start++;
        }

        if (start >= span.Length)
        {
            return false;
        }

        var rest = span[start..];
        var separator = rest.IndexOf('/');
        if (separator < 0)
        {
            pluginId = rest.ToString();
            return true;
        }

        pluginId = rest[..separator].ToString();
        relativePath = NormalizeRelativePath(rest[(separator + 1)..]);
        return true;
    }

    /// <summary>
    /// 去掉相对路径中的空段
    /// </summary>
    /// <param name="path">去掉插件标识后的路径</param>
    /// <returns>单斜杠分隔的相对路径</returns>
    private static string NormalizeRelativePath(ReadOnlySpan<char> path)
    {
        if (path.IsEmpty)
        {
            return string.Empty;
        }

        if (path[0] != '/' && path[^1] != '/' && path.IndexOf("//", StringComparison.Ordinal) < 0)
        {
            return path.ToString();
        }

        var builder = new StringBuilder(path.Length);
        while (!path.IsEmpty)
        {
            var separator = path.IndexOf('/');
            var segment = separator < 0 ? path : path[..separator];
            if (!segment.IsEmpty)
            {
                if (builder.Length > 0)
                {
                    builder.Append('/');
                }

                builder.Append(segment);
            }

            if (separator < 0)
            {
                break;
            }

            path = path[(separator + 1)..];
        }

        return builder.ToString();
    }

    /// <summary>
    /// 前端资源请求归属
    /// </summary>
    private enum AssetResolution
    {
        /// <summary>
        /// 未找到
        /// </summary>
        NotFound,

        /// <summary>
        /// 转交管理控制台提供器
        /// </summary>
        Admin,

        /// <summary>
        /// 归普通插件槽
        /// </summary>
        Plugin
    }
}
