// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;
using Furion.Web.Endpoints;

namespace Furion.Web.Frontend;

/// <summary>
/// 根前端页面的深链回退
/// </summary>
/// <remarks>
/// 用户直接打开前端子页面地址时，请求回到入口页，由前端接管路由。
/// 只处理 GET 和 HEAD，且只处理浏览器要 HTML 的请求。
/// 统一前缀、接口前缀与固定进程前缀下不受影响，根前端停用后深链不再回入口页。
/// </remarks>
internal sealed class FurionRootMountFallback
{
    /// <summary>
    /// 根前端文件提供器
    /// </summary>
    private readonly FurionRootMountFileProvider _fileProvider;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 前端脚本注入目录，空表示不注入脚本
    /// </summary>
    private readonly FurionFrontendScriptCatalog? _scripts;

    /// <summary>
    /// 当前是否有根前端入口页，1 表示有
    /// </summary>
    private int _hasEntry;

    /// <summary>
    /// 缓存的入口页注入结果
    /// </summary>
    private CachedEntry? _cachedEntry;

    /// <summary>
    /// 尝试注入入口页的次数
    /// </summary>
    private int _injectionCount;

    /// <summary>
    /// 初始化根前端深链回退
    /// </summary>
    /// <param name="fileProvider">根前端文件提供器</param>
    /// <param name="options">大脑配置，空时使用默认前缀</param>
    /// <param name="scripts">前端脚本注入目录，默认空时不注入脚本</param>
    /// <exception cref="ArgumentNullException">文件提供器为空时抛出</exception>
    public FurionRootMountFallback(FurionRootMountFileProvider fileProvider, FurionOptions? options = null,
        FurionFrontendScriptCatalog? scripts = null)
    {
        ArgumentNullException.ThrowIfNull(fileProvider);
        _fileProvider = fileProvider;
        _routePrefix = options?.RoutePrefix ?? FurionDefaults.RoutePrefix;
        _scripts = scripts;
    }

    /// <summary>
    /// 订阅插件安装启用升级禁用卸载事件
    /// </summary>
    /// <param name="eventBus">事件总线</param>
    /// <exception cref="ArgumentNullException">事件总线为空时抛出</exception>
    public void Subscribe(IFurionEventBus eventBus)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        FurionOwnedEventSubscription.Subscribe<FurionPluginInstalledEvent>(eventBus, OnChanged, FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginEnabledEvent>(eventBus, OnChanged, FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginUpgradedEvent>(eventBus, OnChanged, FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginDisabledEvent>(eventBus, OnChanged, FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, OnChanged, FurionDefaults.BrainId);
    }

    /// <summary>
    /// 插件状态变化后同步入口页存在标记
    /// </summary>
    /// <typeparam name="T">事件负载类型</typeparam>
    /// <param name="payload">事件负载</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task OnChanged<T>(T payload, CancellationToken cancellationToken)
    {
        Synchronize();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 刷新入口页存在标记并清空注入缓存
    /// </summary>
    public void Synchronize()
    {
        Volatile.Write(ref _cachedEntry, null);
        Volatile.Write(ref _hasEntry, _fileProvider.GetEntryFile().Exists ? 1 : 0);
    }

    /// <summary>
    /// 当前是否已缓存入口页注入结果
    /// </summary>
    internal bool HasCachedEntry => Volatile.Read(ref _cachedEntry) is not null;

    /// <summary>
    /// 尝试注入入口页的次数
    /// </summary>
    internal int InjectionCount => Volatile.Read(ref _injectionCount);

    /// <summary>
    /// 把根前端深链请求回送到入口页
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="next">后续请求委托</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文或后续委托为空时抛出</exception>
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var path = context.Request.Path;
        var accept = context.Request.Headers.Accept.ToString();
        if (Volatile.Read(ref _hasEntry) == 0
            || (context.Request.Method != HttpMethods.Get && context.Request.Method != HttpMethods.Head)
            || FurionReservedPathPolicy.IsPlatformPath(path, _routePrefix)
            || !accept.Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var entry = _fileProvider.GetEntryFile();
        if (!entry.Exists)
        {
            Volatile.Write(ref _cachedEntry, null);
            await next(context).ConfigureAwait(false);
            return;
        }

        FurionFrontendSecurityHeaders.Apply(context.Response);
        FurionFrontendCachePolicy.ApplyFallbackHtml(context.Response, _fileProvider.FindActiveRecord());
        context.Response.ContentType = FurionFrontendContentTypes.HtmlContentType;
        var bytes = GetInjectedContent(entry, context.Request.PathBase.Value);
        if (bytes is not null)
        {
            context.Response.ContentLength = bytes.Length;
            if (context.Request.Method != HttpMethods.Head)
            {
                await context.Response.Body.WriteAsync(bytes, context.RequestAborted).ConfigureAwait(false);
            }

            return;
        }

        await context.Response.SendFileAsync(entry, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取或复用入口页注入结果
    /// </summary>
    /// <param name="entry">入口文件信息</param>
    /// <param name="pathBase">宿主请求路径基址</param>
    /// <returns>注入后的字节，无法注入时为空</returns>
    private byte[]? GetInjectedContent(IFileInfo entry, string? pathBase)
    {
        var source = entry.PhysicalPath ?? entry.Name;
        var normalizedPathBase = pathBase ?? string.Empty;
        var record = _fileProvider.FindActiveRecord();
        var scriptVersion = _scripts?.Version ?? 0L;
        var cached = Volatile.Read(ref _cachedEntry);
        if (cached is not null
            && string.Equals(cached.Source, source, StringComparison.Ordinal)
            && cached.LastModified == entry.LastModified
            && cached.Length == entry.Length
            && string.Equals(cached.PathBase, normalizedPathBase, StringComparison.Ordinal)
            && cached.ScriptsVersion == scriptVersion)
        {
            return cached.Content;
        }

        IReadOnlyList<FurionFrontendScript>? scripts = null;
        if (_scripts is not null)
        {
            scripts = _scripts.GetScripts(record?.PluginId, out scriptVersion);
        }

        Interlocked.Increment(ref _injectionCount);
        var baseHref = FurionHtmlBaseInjector.BuildBaseHref(normalizedPathBase, string.Empty);
        var routePrefix = FurionHtmlBaseInjector.BuildRoutePrefix(normalizedPathBase, _routePrefix);
        var targetPrefix = baseHref.Length > 1 ? baseHref.TrimEnd('/') : string.Empty;
        var rewritePaths = record?.Manifest.Frontend?.RewritePaths;
        if (!FurionHtmlBaseInjector.TryInject(entry, baseHref, routePrefix, targetPrefix, routePrefix, rewritePaths, scripts, out var bytes))
        {
            return null;
        }

        Volatile.Write(ref _cachedEntry, new CachedEntry(source, entry.LastModified, entry.Length, normalizedPathBase, scriptVersion, bytes));
        return bytes;
    }

    /// <summary>
    /// 入口页注入缓存条目
    /// </summary>
    /// <param name="Source">入口文件路径或名称</param>
    /// <param name="LastModified">入口文件最后修改时间</param>
    /// <param name="Length">入口文件长度</param>
    /// <param name="PathBase">宿主请求路径基址</param>
    /// <param name="ScriptsVersion">脚本快照版本号</param>
    /// <param name="Content">注入后的字节</param>
    private sealed record CachedEntry(string Source, DateTimeOffset LastModified, long Length, string PathBase, long ScriptsVersion, byte[] Content);
}
