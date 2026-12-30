// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Furion.Web.Endpoints;
using System.Globalization;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件入口 HTML 基地址注入提供器
/// </summary>
/// <remarks>
/// 插件前端无需写死运行时挂载前缀。
/// 入口 HTML 插入或归一化 base 标签并注入脚本片段，非 HTML 文件原样返回。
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
    private readonly FurionFrontendContentCache _htmlCache;

    /// <summary>
    /// 注入结果缓存的默认总字节预算
    /// </summary>
    private const long DefaultMaxCachedHtmlBytes = 32L * 1024 * 1024;

    /// <summary>
    /// 归属槽位
    /// </summary>
    private readonly FurionPluginMountSlot _slot;

    /// <summary>
    /// 前端脚本注入目录，空表示不注入脚本
    /// </summary>
    private readonly FurionFrontendScriptCatalog? _scripts;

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
    /// <param name="scriptCatalog">前端脚本注入目录，默认空时不注入脚本</param>
    /// <exception cref="ArgumentNullException">任一必填依赖为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">字节预算不是正数时抛出</exception>
    public FurionPluginHtmlBaseFileProvider(IFileProvider inner, IFurionPluginRegistry registry, FurionOptions options,
        IHttpContextAccessor httpContextAccessor, IFurionEventBus? eventBus = null,
        long maxCachedHtmlBytes = DefaultMaxCachedHtmlBytes, FurionPluginMountSlot slot = FurionPluginMountSlot.Plugin,
        FurionFrontendScriptCatalog? scriptCatalog = null)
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
        _htmlCache = new FurionFrontendContentCache(maxCachedHtmlBytes);
        _slot = slot;
        _scripts = scriptCatalog;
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
    internal long CachedHtmlBytes => _htmlCache.Bytes;

    /// <summary>
    /// 当前缓存的注入结果条数
    /// </summary>
    internal int CachedHtmlEntryCount => _htmlCache.Count;

    /// <summary>
    /// 驱逐归属插件的注入结果缓存
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    private void EvictPlugin(string pluginId) => _htmlCache.EvictPlugin(pluginId);

    /// <summary>
    /// 读取缓存条目并按最近使用顺序提升
    /// </summary>
    /// <param name="cacheKey">缓存键</param>
    /// <param name="lastModified">源文件最后修改时间</param>
    /// <param name="length">源文件长度</param>
    /// <param name="content">命中时的注入结果</param>
    /// <returns>命中且源文件未变化时返回真</returns>
    private bool TryGetCached(string cacheKey, DateTimeOffset lastModified, long length, out byte[]? content) =>
        _htmlCache.TryGet(cacheKey, lastModified, length, out content);

    /// <summary>
    /// 写入缓存条目
    /// </summary>
    /// <param name="cacheKey">缓存键</param>
    /// <param name="lastModified">源文件最后修改时间</param>
    /// <param name="length">源文件长度</param>
    /// <param name="content">注入结果</param>
    private void SetCached(string cacheKey, DateTimeOffset lastModified, long length, byte[] content) =>
        _htmlCache.Set(cacheKey, lastModified, length, content);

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
        var scriptVersion = _scripts?.Version ?? 0L;
        var cacheKey = BuildCacheKey(record.PluginId, file, baseHref, routePrefix, scriptVersion);
        if (TryGetCached(cacheKey, file.LastModified, file.Length, out var cachedContent))
        {
            return new FurionHtmlFileInfo(file, cachedContent!);
        }

        IReadOnlyList<FurionFrontendScript>? scripts = null;
        if (_scripts is not null)
        {
            scripts = _scripts.GetScripts(record.PluginId, out scriptVersion);
            cacheKey = BuildCacheKey(record.PluginId, file, baseHref, routePrefix, scriptVersion);
            if (TryGetCached(cacheKey, file.LastModified, file.Length, out cachedContent))
            {
                return new FurionHtmlFileInfo(file, cachedContent!);
            }
        }

        if (!FurionHtmlBaseInjector.TryInject(file, baseHref, routePrefix, null, null, null, scripts, out var content))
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
    /// 拼出注入结果缓存键
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="file">源文件信息</param>
    /// <param name="baseHref">规范基地址</param>
    /// <param name="routePrefix">根槽路由前缀，非根槽为空</param>
    /// <param name="scriptVersion">脚本快照版本号</param>
    /// <returns>缓存键</returns>
    private static string BuildCacheKey(string pluginId, IFileInfo file, string baseHref, string? routePrefix, long scriptVersion) =>
        pluginId + "/" + (file.PhysicalPath ?? file.Name) + "|" + baseHref + "|" + routePrefix + "|"
        + scriptVersion.ToString(CultureInfo.InvariantCulture);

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
