// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Routing;

namespace Furion.Web.Frontend;

/// <summary>
/// 根前端文件提供器
/// </summary>
/// <remarks>
/// 把活跃根前端插件的资源目录挂到宿主根地址，没有活跃根前端时交回宿主管道。
/// 插件自带的 furion 与 api 目录、宿主端点的首段都不被遮蔽。
/// 构建残留与部署配置与插件槽同口径不外发，空子路径的目录查询返回根目录内容。
/// </remarks>
internal sealed class FurionRootMountFileProvider : IFileProvider
{
    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 缓存同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 缓存占位插件标识
    /// </summary>
    private string? _cachedPluginId;

    /// <summary>
    /// 缓存物理根
    /// </summary>
    private FurionPluginFrontendRoot? _cachedRoot;

    /// <summary>
    /// 宿主已登记端点数据源
    /// </summary>
    private readonly IEnumerable<EndpointDataSource> _endpointSources;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 宿主自有路由首段索引
    /// </summary>
    private volatile HostRouteIndex? _hostRoutes;

    /// <summary>
    /// 初始化根前端文件提供器
    /// </summary>
    /// <remarks>
    /// 禁用或卸载后立即清除占位插件的根缓存。
    /// </remarks>
    /// <param name="registry">插件注册中心</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="endpointSources">宿主已登记端点数据源，为空时不额外保留宿主路由首段</param>
    /// <param name="options">大脑配置，空时使用默认前缀</param>
    /// <exception cref="ArgumentNullException">注册中心或事件总线为空时抛出</exception>
    public FurionRootMountFileProvider(IFurionPluginRegistry registry, IFurionEventBus eventBus,
        IEnumerable<EndpointDataSource>? endpointSources = null, FurionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(eventBus);
        _registry = registry;
        _endpointSources = endpointSources ?? [];
        _routePrefix = options?.RoutePrefix ?? FurionDefaults.RoutePrefix;
        FurionPluginReleasePath.Subscribe(eventBus, (pluginId, _) =>
        {
            Evict(pluginId);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// 驱逐归属占位插件的根缓存
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Evict(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            if (string.Equals(_cachedPluginId, pluginId, StringComparison.Ordinal))
            {
                Clear();
            }
        }
    }

    /// <summary>
    /// 清空缓存占位与物理根
    /// </summary>
    private void Clear()
    {
        _cachedPluginId = null;
        _cachedRoot?.Dispose();
        _cachedRoot = null;
    }

    /// <summary>
    /// 当前缓存的占位插件标识
    /// </summary>
    internal string? CachedPluginId
    {
        get
        {
            lock (_sync)
            {
                return _cachedPluginId;
            }
        }
    }

    /// <summary>
    /// 判断相对路径是否属于保留前缀
    /// </summary>
    /// <remarks>
    /// 宿主端点的字面首段同样保留，归属当前根前端插件的端点不参与保留。
    /// 首段为路由参数或捕获的宿主端点无法静态保留。
    /// </remarks>
    /// <param name="relativePath">相对路径</param>
    /// <returns>落在保留前缀内时为真</returns>
    private bool IsReservedPath(string relativePath)
    {
        var segment = FirstSegment(relativePath.TrimStart('/'));
        if (segment.Length == 0)
        {
            return false;
        }

        return FurionReservedPathPolicy.IsPlatformPath(relativePath, _routePrefix) ||
               HostRouteSegments().Contains(segment);
    }

    /// <summary>
    /// 取相对路径首段
    /// </summary>
    /// <param name="trimmed">已去掉起始斜杠的相对路径</param>
    /// <returns>首段，路径为空时为空串</returns>
    private static string FirstSegment(string trimmed)
    {
        var separator = trimmed.IndexOf('/', StringComparison.Ordinal);
        return separator < 0 ? trimmed : trimmed[..separator];
    }

    /// <summary>
    /// 取宿主自有路由首段集合
    /// </summary>
    /// <returns>宿主自有路由首段集合</returns>
    private IReadOnlySet<string> HostRouteSegments()
    {
        var owner = _cachedPluginId;
        if (_hostRoutes is { } cached && string.Equals(cached.Owner, owner, StringComparison.Ordinal))
        {
            return cached.Segments;
        }

        var segments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in _endpointSources)
        {
            foreach (var endpoint in source.Endpoints)
            {
                if (endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { } metadata
                    && (owner is null || string.Equals(metadata.PluginId, owner, StringComparison.Ordinal)))
                {
                    continue;
                }

                if (endpoint is not RouteEndpoint route || route.RoutePattern.RawText is not { Length: > 0 } raw)
                {
                    continue;
                }

                var segment = FirstSegment(raw.TrimStart('/'));
                if (segment.Length > 0 && segment[0] is not ('{' or '*'))
                {
                    segments.Add(segment);
                }
            }
        }

        _hostRoutes = new HostRouteIndex(owner, segments);
        return segments;
    }

    /// <summary>
    /// 宿主自有路由首段索引
    /// </summary>
    /// <remarks>
    /// 首段比较不区分大小写。
    /// </remarks>
    /// <param name="Owner">索引对应的占位插件标识，空表示无根前端</param>
    /// <param name="Segments">宿主自有路由首段集合</param>
    private sealed record HostRouteIndex(string? Owner, IReadOnlySet<string> Segments);

    /// <inheritdoc />
    public IFileInfo GetFileInfo(string subpath)
    {
        if (string.IsNullOrWhiteSpace(subpath))
        {
            return new NotFoundFileInfo(subpath);
        }

        var relativePath = subpath.TrimStart('/');
        if (relativePath.EndsWith('/') || relativePath.EndsWith('\\'))
        {
            return new NotFoundFileInfo(subpath);
        }

        var root = ResolveRoot();
        if (root is null
            || !FurionPluginPaths.IsSafeAssetPath(relativePath)
            || IsReservedPath(relativePath)
            || FurionFrontendAssetPolicy.IsDeniedAssetPath(relativePath))
        {
            return new NotFoundFileInfo(subpath);
        }

        return root.Provider.GetFileInfo(relativePath);
    }

    /// <summary>
    /// 读取当前活跃根前端的入口文件
    /// </summary>
    /// <returns>入口文件信息，无活跃根前端或入口缺失时为未找到</returns>
    internal IFileInfo GetEntryFile()
    {
        var root = ResolveRoot();
        if (root is null)
        {
            return new NotFoundFileInfo("index.html");
        }

        return root.Provider.GetFileInfo(root.Entry);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">子路径为空时抛出</exception>
    public IDirectoryContents GetDirectoryContents(string subpath)
    {
        ArgumentNullException.ThrowIfNull(subpath);
        var relativePath = subpath.TrimStart('/');
        var root = ResolveRoot();
        if (root is null
            || !FurionPluginPaths.IsSafeAssetPath(relativePath)
            || IsReservedPath(relativePath)
            || FurionFrontendAssetPolicy.IsDeniedAssetPath(relativePath))
        {
            return NotFoundDirectoryContents.Singleton;
        }

        return root.Provider.GetDirectoryContents(relativePath);
    }

    /// <inheritdoc />
    public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

    /// <summary>
    /// 解析活跃根前端物理根
    /// </summary>
    /// <returns>物理根，无活跃根前端插件或资源目录缺失时为空</returns>
    private FurionPluginFrontendRoot? ResolveRoot()
    {
        var record = _registry.FindActiveRootMount();
        if (record is null)
        {
            lock (_sync)
            {
                Clear();
            }

            return null;
        }

        var frontend = record.Manifest.Frontend;
        FurionPluginFrontendRoot? root;
        FurionPluginFrontendRoot? stale;
        lock (_sync)
        {
            if (string.Equals(_cachedPluginId, record.PluginId, StringComparison.Ordinal) && _cachedRoot is not null)
            {
                return _cachedRoot;
            }

            if (frontend is null
                || !Directory.Exists(Path.Combine(record.InstallPath, frontend.Path))
                || !FurionPluginFrontendRoot.TryCreate(record.InstallPath, frontend.Path, frontend.Entry, null,
                    out root))
            {
                stale = _cachedRoot;
                _cachedPluginId = null;
                _cachedRoot = null;
                root = null;
            }
            else
            {
                stale = _cachedRoot;
                _cachedPluginId = record.PluginId;
                _cachedRoot = root;
            }
        }

        stale?.Dispose();
        return root;
    }
}
