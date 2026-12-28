// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Furion.Web.Endpoints;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件前端 HTML 与 CSS 的根路径改写提供器
/// </summary>
/// <remarks>
/// 按清单 <c>frontend.rewritePaths</c> 给根绝对地址补当前挂载前缀。
/// 未声明改写路径或挂载前缀是宿主根时原样返回。
/// 改写结果按插件、文件与挂载前缀缓存，插件释放时驱逐。
/// </remarks>
internal sealed class FurionFrontendAssetRewriteFileProvider : IFileProvider
{
    /// <summary>
    /// 缓存条数上限
    /// </summary>
    private const int MaxCachedEntries = 512;

    /// <summary>
    /// 改写结果缓存的默认总字节预算
    /// </summary>
    private const long DefaultMaxCachedBytes = 32L * 1024 * 1024;

    /// <summary>
    /// 可改写文本文件的最大字节数，与 HTML 注入上限一致
    /// </summary>
    private const long MaxRewriteBytes = FurionHtmlBaseInjector.MaxHtmlBytes;

    /// <summary>
    /// 内层前端文件提供器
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
    /// 归属槽位
    /// </summary>
    private readonly FurionPluginMountSlot _slot;

    /// <summary>
    /// 改写结果缓存
    /// </summary>
    private readonly Dictionary<string, LinkedListNode<CachedContent>> _cache = new(StringComparer.Ordinal);

    /// <summary>
    /// 改写结果缓存的最近使用顺序
    /// </summary>
    private readonly LinkedList<CachedContent> _cacheLru = new();

    /// <summary>
    /// 缓存同步锁
    /// </summary>
    private readonly Lock _cacheSync = new();

    /// <summary>
    /// 缓存条目当前占用的字节数
    /// </summary>
    private long _cachedBytes;

    /// <summary>
    /// 改写结果缓存的总字节预算
    /// </summary>
    private readonly long _maxCachedBytes;

    /// <summary>
    /// 初始化根路径改写提供器
    /// </summary>
    /// <param name="inner">内层前端文件提供器</param>
    /// <param name="registry">插件注册中心</param>
    /// <param name="options">大脑配置</param>
    /// <param name="httpContextAccessor">当前请求访问器</param>
    /// <param name="eventBus">事件总线，空表示不订阅插件释放事件</param>
    /// <param name="maxCachedBytes">改写结果缓存的总字节预算，默认 32 MB</param>
    /// <param name="slot">归属槽位，默认插件槽</param>
    /// <exception cref="ArgumentNullException">任一必填依赖为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">字节预算不是正数时抛出</exception>
    public FurionFrontendAssetRewriteFileProvider(IFileProvider inner, IFurionPluginRegistry registry, FurionOptions options,
        IHttpContextAccessor httpContextAccessor, IFurionEventBus? eventBus = null,
        long maxCachedBytes = DefaultMaxCachedBytes, FurionPluginMountSlot slot = FurionPluginMountSlot.Plugin)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpContextAccessor);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCachedBytes, 1);
        _inner = inner;
        _registry = registry;
        _options = options;
        _httpContextAccessor = httpContextAccessor;
        _maxCachedBytes = maxCachedBytes;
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
    /// 当前缓存的改写结果条数
    /// </summary>
    internal int CachedEntryCount
    {
        get
        {
            lock (_cacheSync)
            {
                return _cache.Count;
            }
        }
    }

    /// <summary>
    /// 当前缓存的改写结果总字节数
    /// </summary>
    internal long CachedBytes
    {
        get
        {
            lock (_cacheSync)
            {
                return _cachedBytes;
            }
        }
    }

    /// <inheritdoc />
    public IDirectoryContents GetDirectoryContents(string subpath) => _inner.GetDirectoryContents(subpath);

    /// <inheritdoc />
    public IChangeToken Watch(string filter) => _inner.Watch(filter);

    /// <summary>
    /// 读取文件并按声明改写根绝对地址
    /// </summary>
    /// <remarks>
    /// 未声明改写路径、非 HTML 与 CSS、空文件、超大文件与读取失败原样返回。
    /// 根槽归属活跃根前端，其余按首段插件标识归属，无匹配时按管理槽归属。
    /// </remarks>
    /// <param name="subpath">相对插件前端根的路径</param>
    /// <returns>文件信息</returns>
    /// <exception cref="ArgumentNullException">路径为空时抛出</exception>
    public IFileInfo GetFileInfo(string subpath)
    {
        ArgumentNullException.ThrowIfNull(subpath);
        var record = ResolveRecord(subpath);
        var frontend = record?.Manifest.Frontend;
        if (frontend is null || frontend.RewritePaths is not { Count: > 0 } rewritePaths)
        {
            return _inner.GetFileInfo(subpath);
        }

        var pathBase = _httpContextAccessor.HttpContext?.Request.PathBase.Value;
        var prefixBody = record!.Manifest.GetFrontendPrefixBody(_options.RoutePrefix);
        var baseHref = FurionHtmlBaseInjector.BuildBaseHref(pathBase, prefixBody);
        var targetPrefix = baseHref.Length > 1 ? baseHref.TrimEnd('/') : string.Empty;
        if (targetPrefix.Length == 0)
        {
            return _inner.GetFileInfo(subpath);
        }

        var inner = _inner.GetFileInfo(subpath);
        if (!inner.Exists || inner.IsDirectory || inner.Length is <= 0 or > MaxRewriteBytes)
        {
            return inner;
        }

        var isHtml = FurionFrontendAssetPolicy.IsHtmlPath(subpath) || FurionFrontendAssetPolicy.IsHtmlPath(inner.Name);
        var isCss = FurionFrontendAssetPolicy.IsCssPath(subpath) || FurionFrontendAssetPolicy.IsCssPath(inner.Name);
        if (!isHtml && !isCss)
        {
            return inner;
        }

        var routeBasePrefix = FurionHtmlBaseInjector.BuildRoutePrefix(pathBase, _options.RoutePrefix);
        var cacheKey = record.PluginId + "/" + subpath + "|" + baseHref + "|" + routeBasePrefix + "|" + string.Join("\n", rewritePaths);
        if (TryGetCached(cacheKey, inner.LastModified, inner.Length, out var cached))
        {
            return new RewrittenFileInfo(inner, cached!);
        }

        try
        {
            using var stream = inner.CreateReadStream();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            if (memory.Length is <= 0 or > MaxRewriteBytes)
            {
                return inner;
            }

            var text = Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
            var rewritten = isHtml
                ? FurionFrontendPathRewriter.RewriteHtml(text, targetPrefix, routeBasePrefix, rewritePaths)
                : FurionFrontendPathRewriter.RewriteCss(text, targetPrefix, routeBasePrefix, rewritePaths);
            var content = ReferenceEquals(rewritten, text) ? memory.ToArray() : Encoding.UTF8.GetBytes(rewritten);
            SetCached(cacheKey, inner.LastModified, inner.Length, content);
            return new RewrittenFileInfo(inner, content);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return inner;
        }
    }

    /// <summary>
    /// 驱逐归属插件的改写结果缓存
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    private void EvictPlugin(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_cacheSync)
        {
            var node = _cacheLru.First;
            while (node is not null)
            {
                var next = node.Next;
                if (string.Equals(FurionPluginPaths.FirstSegment(node.Value.Key), pluginId, StringComparison.Ordinal))
                {
                    _cache.Remove(node.Value.Key);
                    _cacheLru.Remove(node);
                    _cachedBytes -= node.Value.Content.Length;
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
    /// <param name="content">命中时的改写结果</param>
    /// <returns>命中且源文件未变化时返回真</returns>
    private bool TryGetCached(string cacheKey, DateTimeOffset lastModified, long length, out byte[]? content)
    {
        lock (_cacheSync)
        {
            if (!_cache.TryGetValue(cacheKey, out var node)
                || node.Value.LastModified != lastModified
                || node.Value.Length != length)
            {
                content = null;
                return false;
            }

            _cacheLru.Remove(node);
            _cacheLru.AddFirst(node);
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
    /// <param name="content">改写结果</param>
    private void SetCached(string cacheKey, DateTimeOffset lastModified, long length, byte[] content)
    {
        lock (_cacheSync)
        {
            if (_cache.Remove(cacheKey, out var existing))
            {
                _cacheLru.Remove(existing);
                _cachedBytes -= existing.Value.Content.Length;
            }

            if (content.Length > _maxCachedBytes)
            {
                return;
            }

            while ((_cachedBytes + content.Length > _maxCachedBytes || _cache.Count >= MaxCachedEntries)
                   && _cacheLru.Last is { } tail)
            {
                _cache.Remove(tail.Value.Key);
                _cacheLru.RemoveLast();
                _cachedBytes -= tail.Value.Content.Length;
            }

            var node = _cacheLru.AddFirst(new CachedContent(cacheKey, lastModified, length, content));
            _cache[cacheKey] = node;
            _cachedBytes += content.Length;
        }
    }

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
    /// 一条改写结果缓存
    /// </summary>
    /// <param name="Key">缓存键</param>
    /// <param name="LastModified">源文件最后修改时间</param>
    /// <param name="Length">源文件长度</param>
    /// <param name="Content">改写后的字节</param>
    private sealed record CachedContent(string Key, DateTimeOffset LastModified, long Length, byte[] Content);

    /// <summary>
    /// 改写后的文件信息
    /// </summary>
    /// <param name="inner">原文件信息</param>
    /// <param name="content">改写后的内容</param>
    private sealed class RewrittenFileInfo(IFileInfo inner, byte[] content) : IFileInfo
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
