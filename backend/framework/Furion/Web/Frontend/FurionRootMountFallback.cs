// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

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
    /// 当前是否有根前端入口页，1 表示有
    /// </summary>
    private int _hasEntry;

    /// <summary>
    /// 初始化根前端深链回退
    /// </summary>
    /// <param name="fileProvider">根前端文件提供器</param>
    /// <param name="options">大脑配置，空时使用默认前缀</param>
    /// <exception cref="ArgumentNullException">文件提供器为空时抛出</exception>
    public FurionRootMountFallback(FurionRootMountFileProvider fileProvider, FurionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(fileProvider);
        _fileProvider = fileProvider;
        _routePrefix = options?.RoutePrefix ?? FurionDefaults.RoutePrefix;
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
    /// 按入口页是否存在刷新标记
    /// </summary>
    public void Synchronize() => Volatile.Write(ref _hasEntry, _fileProvider.GetEntryFile().Exists ? 1 : 0);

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
            || path.StartsWithSegments(_routePrefix)
            || path.StartsWithSegments(FurionDefaults.ApiRoutePrefix)
            || !accept.Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var entry = _fileProvider.GetEntryFile();
        if (!entry.Exists)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        FurionFrontendSecurityHeaders.Apply(context.Response);
        context.Response.ContentType = "text/html; charset=utf-8";
        var baseHref = (context.Request.PathBase.Value ?? string.Empty).TrimEnd('/') + "/";
        try
        {
            using var stream = entry.CreateReadStream();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            if (memory.Length is > 0 and <= FurionHtmlBaseInjector.MaxHtmlBytes)
            {
                var html = Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
                var injected = FurionHtmlBaseInjector.Inject(html, baseHref);
                if (!ReferenceEquals(injected, html))
                {
                    var bytes = Encoding.UTF8.GetBytes(injected);
                    context.Response.ContentLength = bytes.Length;
                    if (context.Request.Method != HttpMethods.Head)
                    {
                        await context.Response.Body.WriteAsync(bytes, context.RequestAborted).ConfigureAwait(false);
                    }

                    return;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        await context.Response.SendFileAsync(entry, context.RequestAborted).ConfigureAwait(false);
    }
}
