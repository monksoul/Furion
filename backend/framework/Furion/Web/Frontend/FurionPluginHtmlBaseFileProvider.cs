// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Endpoints;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件入口 HTML 基地址注入提供器
/// </summary>
/// <remarks>
/// 插件前端无需写死运行时挂载前缀。
/// 入口 HTML 插入 base 标签，已声明 base 的 HTML 原样返回。
/// 非 HTML 文件原样返回。
/// </remarks>
internal sealed class FurionPluginHtmlBaseFileProvider : IFileProvider
{
    /// <summary>
    /// 允许注入的最大 HTML 字节数
    /// </summary>
    private const long MaxHtmlBytes = 4 * 1024 * 1024;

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
    /// 初始化 HTML 基地址注入提供器
    /// </summary>
    /// <param name="inner">内层插件前端文件提供器</param>
    /// <param name="registry">插件注册中心</param>
    /// <param name="options">大脑配置</param>
    /// <param name="httpContextAccessor">当前请求访问器</param>
    /// <param name="eventBus">事件总线，空表示不订阅插件释放事件</param>
    /// <param name="maxCachedHtmlBytes">注入结果缓存的总字节预算，默认 32 MB</param>
    /// <exception cref="ArgumentNullException">任一必填依赖为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">字节预算不是正数时抛出</exception>
    public FurionPluginHtmlBaseFileProvider(IFileProvider inner, IFurionPluginRegistry registry, FurionOptions options,
        IHttpContextAccessor httpContextAccessor, IFurionEventBus? eventBus = null,
        long maxCachedHtmlBytes = DefaultMaxCachedHtmlBytes)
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
    /// 注入结果缓存的总字节预算
    /// </summary>
    internal long MaxCachedHtmlBytes => _maxCachedHtmlBytes;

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
                if (string.Equals(FirstSegment(node.Value.Key), pluginId, StringComparison.Ordinal))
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
    /// 空文件、超大文件与已声明 base 的 HTML 原样返回。
    /// 归属插件未声明前端或基地址为空时原样返回，IO 或权限错误也按原文件返回。
    /// </remarks>
    /// <param name="subpath">相对插件前端根的路径</param>
    /// <returns>文件信息</returns>
    /// <exception cref="ArgumentNullException">路径为空时抛出</exception>
    public IFileInfo GetFileInfo(string subpath)
    {
        ArgumentNullException.ThrowIfNull(subpath);
        var file = _inner.GetFileInfo(subpath);
        if (!file.Exists || file.IsDirectory || !IsHtml(subpath) || file.Length is <= 0 or > MaxHtmlBytes)
        {
            return file;
        }

        var pluginId = FirstSegment(subpath);
        if (pluginId.Length == 0 || _registry.FindActive(pluginId) is not { Manifest.Frontend: not null } record)
        {
            return file;
        }

        var baseHref = BuildBaseHref(record);
        if (baseHref.Length == 0)
        {
            return file;
        }

        var cacheKey = subpath + "|" + baseHref;
        if (TryGetCached(cacheKey, file.LastModified, file.Length, out var cachedContent))
        {
            return new FurionHtmlFileInfo(file, cachedContent!);
        }

        byte[] content;
        try
        {
            using var stream = file.CreateReadStream();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var html = Encoding.UTF8.GetString(memory.ToArray());
            if (html.Contains("<base", StringComparison.OrdinalIgnoreCase))
            {
                return file;
            }

            var injected = InjectBase(html, baseHref);
            if (ReferenceEquals(injected, html))
            {
                return file;
            }

            content = Encoding.UTF8.GetBytes(injected);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return file;
        }

        SetCached(cacheKey, file.LastModified, file.Length, content);
        return new FurionHtmlFileInfo(file, content);
    }

    /// <inheritdoc />
    public IChangeToken Watch(string filter) => _inner.Watch(filter);

    /// <summary>
    /// 判断路径是否为 HTML
    /// </summary>
    /// <param name="subpath">相对路径</param>
    /// <returns>是 HTML 时为真</returns>
    private static bool IsHtml(string subpath) =>
        subpath.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
        || subpath.EndsWith(".htm", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 取相对路径的第一段
    /// </summary>
    /// <param name="subpath">相对路径</param>
    /// <returns>第一段，空路径时为空串</returns>
    private static string FirstSegment(string subpath)
    {
        var trimmed = subpath.TrimStart('/');
        var slash = trimmed.IndexOf('/');
        return slash < 0 ? trimmed : trimmed[..slash];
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
        var pathBase = _httpContextAccessor.HttpContext?.Request.PathBase.Value ?? string.Empty;
        var prefixBody = record.Manifest.GetFrontendPrefixBody(_options.RoutePrefix);
        var builder = new StringBuilder(pathBase.TrimEnd('/'));
        builder.Append('/');
        if (prefixBody.Length > 0)
        {
            builder.Append(prefixBody).Append('/');
        }

        return builder.ToString();
    }

    /// <summary>
    /// 在 HTML 中插入 base 标签
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="baseHref">基地址</param>
    /// <returns>注入后的 HTML</returns>
    private static string InjectBase(string html, string baseHref)
    {
        var tag = "<base href=\"" + HtmlEncoder.Default.Encode(baseHref) + "\">";
        var headIndex = html.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
        if (headIndex >= 0)
        {
            var headEnd = html.IndexOf('>', headIndex + 1);
            if (headEnd >= 0)
            {
                return html.Insert(headEnd + 1, tag);
            }
        }

        var htmlIndex = html.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
        if (htmlIndex < 0)
        {
            return tag + html;
        }

        var htmlEnd = html.IndexOf('>', htmlIndex + 1);
        if (htmlEnd >= 0)
        {
            return html.Insert(htmlEnd + 1, tag);
        }

        return tag + html;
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
