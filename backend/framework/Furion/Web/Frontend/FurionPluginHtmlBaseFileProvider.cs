// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Furion.Web.Endpoints;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件入口 HTML 基地址注入提供器
/// </summary>
/// <remarks>
/// 插件前端无需写死运行时挂载前缀。
/// 入口 HTML 插入或归一化 base 标签，非 HTML 文件原样返回。
/// 根槽额外注入路由前缀 meta。
/// </remarks>
internal sealed class FurionPluginHtmlBaseFileProvider : IFileProvider
{
    /// <summary>
    /// 内层插件前端文件提供器
    /// </summary>
    private readonly IFileProvider _inner;

    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 当前请求访问器
    /// </summary>
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 已注入 base 的 HTML 字节缓存
    /// </summary>
    private readonly Dictionary<string, LinkedListNode<CachedHtml>> _htmlCache = new(StringComparer.Ordinal);

    /// <summary>
    /// 注入结果缓存的最近使用顺序
    /// </summary>
    private readonly LinkedList<CachedHtml> _htmlCacheLru = new();

    /// <summary>
    /// 缓存同步锁
    /// </summary>
    private readonly Lock _cacheSync = new();

    /// <summary>
    /// 缓存条目当前占用的字节数
    /// </summary>
    private long _cachedHtmlBytes;

    /// <summary>
    /// 缓存条数上限
    /// </summary>
    private const int MaxCachedHtmlEntries = 512;

    /// <summary>
    /// 注入结果缓存的默认总字节预算
    /// </summary>
    private const long DefaultMaxCachedHtmlBytes = 32L * 1024 * 1024;

    /// <summary>
    /// 注入结果缓存的总字节预算
    /// </summary>
    private readonly long _maxCachedHtmlBytes;

    /// <summary>
    /// 归属槽位
    /// </summary>
    private readonly FurionPluginMountSlot _slot;

    /// <summary>
    /// 初始化 HTML 基地址注入提供器
    /// </summary>
    /// <param name="inner">内层插件前端文件提供器</param>
    /// <param name="registry">插件注册中心</param>
    /// <param name="options">大脑配置</param>
    /// <param name="httpContextAccessor">当前请求访问器</param>
    /// <param name="eventBus">事件总线，空表示不订阅插件释放事件</param>
    /// <param name="maxCachedHtmlBytes">注入结果缓存的总字节预算，默认 32 MB</param>
    /// <param name="slot">归属槽位，默认插件槽</param>
    /// <exception cref="ArgumentNullException">任一必填依赖为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">字节预算不是正数时抛出</exception>
    public FurionPluginHtmlBaseFileProvider(IFileProvider inner, IFurionPluginRegistry registry, FurionOptions options,
        IHttpContextAccessor httpContextAccessor, IFurionEventBus? eventBus = null,
        long maxCachedHtmlBytes = DefaultMaxCachedHtmlBytes, FurionPluginMountSlot slot = FurionPluginMountSlot.Plugin)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpContextAccessor);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCachedHtmlBytes, 1);
        _inner = inner;
        _registry = registry;
        _options = options;
        _httpContextAccessor = httpContextAccessor;
        _maxCachedHtmlBytes = maxCachedHtmlBytes;
        _slot = slot;
        if (eventBus is not null)
        {
            FurionPluginReleasePath.Subscribe(eventBus, (pluginId, _) =>
            {
                EvictPlugin(pluginId);
                return Task.CompletedTask;
            });
        }
    }

    /// <summary>
    /// 当前缓存的注入结果总字节数
    /// </summary>
    internal long CachedHtmlBytes
    {
        get
        {
            lock (_cacheSync)
            {
                return _cachedHtmlBytes;
            }
        }
    }

    /// <summary>
    /// 当前缓存的注入结果条数
    /// </summary>
    internal int CachedHtmlEntryCount
    {
        get
        {
            lock (_cacheSync)
            {
                return _htmlCache.Count;
            }
        }
    }

    /// <summary>
    /// 驱逐归属插件的注入结果缓存
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    private void EvictPlugin(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_cacheSync)
        {
            var node = _htmlCacheLru.First;
            while (node is not null)
            {
                var next = node.Next;
                if (string.Equals(FurionPluginPaths.FirstSegment(node.Value.Key), pluginId, StringComparison.Ordinal))
                {
                    _htmlCache.Remove(node.Value.Key);
                    _htmlCacheLru.Remove(node);
                    _cachedHtmlBytes -= node.Value.Content.Length;
                }

                node = next;
            }
        }
    }

    /// <summary>
    /// 读取缓存条目并按最近使用顺序提升
    /// </summary>
    /// <param name="cacheKey">缓存键</param>
    /// <param name="lastModified">源文件最后修改时间</param>
    /// <param name="length">源文件长度</param>
    /// <param name="content">命中时的注入结果</param>
    /// <returns>命中且源文件未变化时返回真</returns>
    private bool TryGetCached(string cacheKey, DateTimeOffset lastModified, long length, out byte[]? content)
    {
        lock (_cacheSync)
        {
            if (!_htmlCache.TryGetValue(cacheKey, out var node)
                || node.Value.LastModified != lastModified
                || node.Value.Length != length)
            {
                content = null;
                return false;
            }

            _htmlCacheLru.Remove(node);
            _htmlCacheLru.AddFirst(node);
            content = node.Value.Content;
            return true;
        }
    }

    /// <summary>
    /// 写入缓存条目
    /// </summary>
    /// <param name="cacheKey">缓存键</param>
    /// <param name="lastModified">源文件最后修改时间</param>
    /// <param name="length">源文件长度</param>
    /// <param name="content">注入结果</param>
    private void SetCached(string cacheKey, DateTimeOffset lastModified, long length, byte[] content)
    {
        lock (_cacheSync)
        {
            if (_htmlCache.Remove(cacheKey, out var existing))
            {
                _htmlCacheLru.Remove(existing);
                _cachedHtmlBytes -= existing.Value.Content.Length;
            }

            if (content.Length > _maxCachedHtmlBytes)
            {
                return;
            }

            while ((_cachedHtmlBytes + content.Length > _maxCachedHtmlBytes || _htmlCache.Count >= MaxCachedHtmlEntries)
                   && _htmlCacheLru.Last is { } tail)
            {
                _htmlCache.Remove(tail.Value.Key);
                _htmlCacheLru.RemoveLast();
                _cachedHtmlBytes -= tail.Value.Content.Length;
            }

            var node = _htmlCacheLru.AddFirst(new CachedHtml(cacheKey, lastModified, length, content));
            _htmlCache[cacheKey] = node;
            _cachedHtmlBytes += content.Length;
        }
    }

    /// <inheritdoc />
    public IDirectoryContents GetDirectoryContents(string subpath) => _inner.GetDirectoryContents(subpath);

    /// <summary>
    /// 读取文件，入口 HTML 注入插件基地址
    /// </summary>
    /// <remarks>
    /// 缺失、空文件、非 HTML 与超大文件原样返回。
    /// 根槽归属活跃根前端，其余按首段插件标识归属，无匹配时按管理槽归属。
    /// 归属插件未声明前端、基地址为空或读取失败时原样返回。
    /// </remarks>
    /// <param name="subpath">相对插件前端根的路径</param>
    /// <returns>文件信息</returns>
    /// <exception cref="ArgumentNullException">路径为空时抛出</exception>
    public IFileInfo GetFileInfo(string subpath)
    {
        ArgumentNullException.ThrowIfNull(subpath);
        var file = _inner.GetFileInfo(subpath);
        if (!file.Exists || file.IsDirectory
            || (!FurionFrontendAssetPolicy.IsHtmlPath(subpath) && !FurionFrontendAssetPolicy.IsHtmlPath(file.Name))
            || file.Length is <= 0 or > FurionHtmlBaseInjector.MaxHtmlBytes)
        {
            return file;
        }

        var record = ResolveRecord(subpath);
        if (record?.Manifest.Frontend is null)
        {
            return file;
        }

        var baseHref = BuildBaseHref(record);
        if (baseHref.Length == 0)
        {
            return file;
        }

        var routePrefix = _slot is FurionPluginMountSlot.Root
            ? FurionHtmlBaseInjector.BuildRoutePrefix(
                _httpContextAccessor.HttpContext?.Request.PathBase.Value, _options.RoutePrefix)
            : null;
        var cacheKey = record.PluginId + "/" + (file.PhysicalPath ?? file.Name) + "|" + baseHref + "|" + routePrefix;
        if (TryGetCached(cacheKey, file.LastModified, file.Length, out var cachedContent))
        {
            return new FurionHtmlFileInfo(file, cachedContent!);
        }

        if (!FurionHtmlBaseInjector.TryInject(file, baseHref, routePrefix, out var content))
        {
            return file;
        }

        SetCached(cacheKey, file.LastModified, file.Length, content);
        return new FurionHtmlFileInfo(file, content);
    }

    /// <inheritdoc />
    public IChangeToken Watch(string filter) => _inner.Watch(filter);

    /// <summary>
    /// 查找归属槽位的活跃插件记录
    /// </summary>
    /// <param name="subpath">相对路径</param>
    /// <returns>插件记录，无匹配时为空</returns>
    private FurionPluginRecord? ResolveRecord(string subpath)
    {
        if (_slot is FurionPluginMountSlot.Root)
        {
            return _registry.FindActiveRootMount();
        }

        var pluginId = FurionPluginPaths.FirstSegment(subpath);
        var record = pluginId.Length == 0 ? null : _registry.FindActive(pluginId);
        return record ?? _registry.FindActiveAdminMount();
    }

    /// <summary>
    /// 拼出插件前端基地址
    /// </summary>
    /// <remarks>
    /// 根槽的基地址是宿主根，其余槽用各自前缀。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <returns>带尾随斜杠的基地址</returns>
    private string BuildBaseHref(FurionPluginRecord record)
    {
        var pathBase = _httpContextAccessor.HttpContext?.Request.PathBase.Value;
        var prefixBody = record.Manifest.GetFrontendPrefixBody(_options.RoutePrefix);
        return FurionHtmlBaseInjector.BuildBaseHref(pathBase, prefixBody);
    }

    /// <summary>
    /// 一条 HTML 注入结果缓存
    /// </summary>
    /// <param name="Key">缓存键</param>
    /// <param name="LastModified">源文件最后修改时间</param>
    /// <param name="Length">源文件长度</param>
    /// <param name="Content">注入后的字节</param>
    private sealed record CachedHtml(string Key, DateTimeOffset LastModified, long Length, byte[] Content);

    /// <summary>
    /// 注入后的 HTML 文件信息
    /// </summary>
    /// <param name="inner">原文件信息</param>
    /// <param name="content">注入后的内容</param>
    private sealed class FurionHtmlFileInfo(IFileInfo inner, byte[] content) : IFileInfo
    {
        /// <inheritdoc />
        public bool Exists => true;

        /// <inheritdoc />
        public long Length => content.Length;

        /// <inheritdoc />
        public string? PhysicalPath => null;

        /// <inheritdoc />
        public string Name => inner.Name;

        /// <inheritdoc />
        public DateTimeOffset LastModified => inner.LastModified;

        /// <inheritdoc />
        public bool IsDirectory => false;

        /// <inheritdoc />
        public Stream CreateReadStream() => new ReadOnlyMemoryStream(content);
    }
}
