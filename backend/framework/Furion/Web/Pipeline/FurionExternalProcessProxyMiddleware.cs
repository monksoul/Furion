// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Web.Endpoints;
using Microsoft.Net.Http.Headers;

namespace Furion.Web.Pipeline;

/// <summary>
/// 进程型插件反向代理中间件
/// </summary>
/// <remarks>
/// 把统一路由前缀开头的请求转给插件进程。
/// 超过插件调用限时没响应按网关失败处理，已开始响应则断开连接。
/// 转发时改写 Location 与 Cookie 路径。
/// </remarks>
/// <param name="next">后续管道</param>
/// <param name="host">进程型插件宿主</param>
/// <param name="httpClientFactory">HTTP 客户端工厂</param>
/// <param name="logger">运行日志</param>
/// <param name="options">大脑配置，默认空，为空时使用默认配置</param>
internal sealed class FurionExternalProcessProxyMiddleware(
    RequestDelegate next,
    FurionExternalProcessHost host,
    IHttpClientFactory httpClientFactory,
    ILogger<FurionExternalProcessProxyMiddleware> logger,
    FurionOptions? options = null)
{
    /// <summary>
    /// 只能在一跳之间存在的响应头
    /// </summary>
    /// <remarks>
    /// 反代不得把逐跳头原样回写给客户端。
    /// </remarks>
    private static readonly FrozenSet<string> s_hopByHopHeaders = new[]
    {
        HeaderNames.Connection, HeaderNames.KeepAlive, HeaderNames.ProxyAuthenticate,
        HeaderNames.ProxyAuthorization, HeaderNames.ProxyConnection, "TE", HeaderNames.Trailer,
        HeaderNames.TransferEncoding, HeaderNames.Upgrade
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 统一路由前缀，无尾斜杠
    /// </summary>
    private readonly string _routePrefix = ResolveRoutePrefix(options);

    /// <summary>
    /// 统一路由前缀，带尾斜杠
    /// </summary>
    private readonly string _proxyPrefix = ResolveRoutePrefix(options) + "/";

    /// <summary>
    /// 固定进程代理前缀
    /// </summary>
    private readonly string _fixedPrefix = ResolveRoutePrefix(options) + "/" + FurionDefaults.FixedProcessMountSegment;

    /// <summary>
    /// 解析统一路由前缀
    /// </summary>
    /// <param name="options">大脑配置，空时使用默认配置</param>
    /// <returns>无尾斜杠的统一路由前缀</returns>
    private static string ResolveRoutePrefix(FurionOptions? options) =>
        (options?.RoutePrefix ?? FurionDefaults.RoutePrefix).TrimEnd('/');

    /// <summary>
    /// 转发超时
    /// </summary>
    private readonly TimeSpan _forwardTimeout =
        options?.PluginCall.InvocationTimeout ?? FurionDefaults.PluginInvocationTimeout;

    /// <summary>
    /// 代理请求
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Response.HasStarted)
        {
            await next(context);
            return;
        }

        var path = context.Request.Path.ToUriComponent();
        var pathBase = context.Request.PathBase.ToUriComponent();

        if (path.Equals(_fixedPrefix, StringComparison.Ordinal)
            || path.StartsWith(_fixedPrefix + "/", StringComparison.Ordinal))
        {
            var fixedRest = path.Length > _fixedPrefix.Length ? path[(_fixedPrefix.Length + 1)..] : string.Empty;
            var fixedSeparator = fixedRest.IndexOf('/');
            var fixedPluginId = fixedSeparator < 0 ? fixedRest : fixedRest[..fixedSeparator];
            if (fixedPluginId.Length > 0
                && CanForwardToPlugin(context)
                && host.TryGetProxyTarget(fixedPluginId, FurionPluginMountSlot.Fixed, out var fixedPort,
                    out var fixedToken, out _))
            {
                var publicPrefix = pathBase + _fixedPrefix + "/" + fixedPluginId;
                await ForwardAsync(context, fixedPluginId, fixedPort, fixedToken, path, publicPrefix, publicPrefix);
                return;
            }

            await next(context);
            return;
        }

        if (path.Equals(_proxyPrefix.TrimEnd('/'), StringComparison.Ordinal)
            || path.StartsWith(_proxyPrefix, StringComparison.Ordinal))
        {
            if (CanForwardToPlugin(context)
                && host.TryGetProxyTarget(FurionPluginMountSlot.Admin, out var adminPort, out var adminToken))
            {
                var adminPrefix = pathBase + _proxyPrefix.TrimEnd('/');
                await ForwardAsync(context, "admin", adminPort, adminToken, path, adminPrefix, adminPrefix);
                return;
            }

            if (path.StartsWith(_proxyPrefix, StringComparison.Ordinal))
            {
                var rest = path[_proxyPrefix.Length..];
                var separator = rest.IndexOf('/');
                var pluginId = separator < 0 ? rest : rest[..separator];
                if (pluginId.Length > 0
                    && CanForwardToPlugin(context)
                    && host.TryGetProxyTarget(pluginId, FurionPluginMountSlot.Plugin, out var port,
                        out var channelToken, out var preservePath))
                {
                    var suffix = separator < 0 ? string.Empty : rest[separator..];
                    var targetPath = preservePath ? path : suffix;
                    var publicPrefix = pathBase + _proxyPrefix + pluginId;
                    await ForwardAsync(context, pluginId, port, channelToken, targetPath, publicPrefix, publicPrefix);
                    return;
                }
            }
        }

        if (CanForwardToPlugin(context)
            && !context.Response.HasStarted
            && !IsRootReservedPath(path)
            && host.TryGetProxyTarget(FurionPluginMountSlot.Root, out var rootPort, out var rootToken))
        {
            var cookiePath = pathBase.Length == 0 ? "/" : pathBase;
            await ForwardAsync(context, "root", rootPort, rootToken, path, pathBase, cookiePath);
            return;
        }

        await next(context);
    }

    /// <summary>
    /// 判断请求能否交给插件进程代理
    /// </summary>
    /// <remarks>
    /// 宿主已注册端点时返回假。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>宿主没有匹配端点时返回真</returns>
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    internal static bool CanForwardToPlugin(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetEndpoint() is null;
    }

    /// <summary>
    /// 判断路径是否保留给宿主或非根进程入口
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <returns>保留给宿主时返回真</returns>
    private bool IsRootReservedPath(string path)
        => FurionReservedPathPolicy.IsPlatformPath(path, _routePrefix);

    /// <summary>
    /// 判断请求是否为 WebSocket 升级
    /// </summary>
    /// <param name="request">HTTP 请求</param>
    /// <returns>是 WebSocket 升级时返回真</returns>
    /// <exception cref="ArgumentNullException">请求为空时抛出</exception>
    internal static bool IsWebSocketUpgrade(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Headers.Upgrade.Count > 0
               && request.Headers.Upgrade.ToString().Contains("websocket", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 把请求转发到进程回环端口
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="port">回环端口</param>
    /// <param name="channelToken">宿主到子进程的通道令牌</param>
    /// <param name="targetPath">转发到子进程的路径</param>
    /// <param name="publicPrefix">宿主公开前缀</param>
    /// <param name="cookiePath">Cookie 收敛路径</param>
    private async Task ForwardAsync(HttpContext context, string pluginId, int port, string? channelToken,
        string targetPath, string publicPrefix, string cookiePath)
    {
        var target = FurionLoopbackAddress.Url(port, targetPath);
        var request = context.Request;
        if (IsWebSocketUpgrade(request))
        {
            await FurionProblemResponse.WriteAsync(
                context,
                StatusCodes.Status501NotImplemented,
                FurionDefaults.PluginProcessProxyWebSocketUnsupportedCode,
                "Not Implemented",
                "The process plugin proxy does not support WebSocket upgrades.",
                cancellationToken: context.RequestAborted).ConfigureAwait(false);
            return;
        }

        using var outgoing = new HttpRequestMessage(new HttpMethod(request.Method),
            target + (request.QueryString.HasValue ? request.QueryString.Value : string.Empty));
        foreach (var header in request.Headers)
        {
            if (IsUntrustedRequestHeader(header.Key))
            {
                continue;
            }

            outgoing.Headers.TryAddWithoutValidation(header.Key, [.. header.Value]);
        }

        if (!string.IsNullOrEmpty(channelToken))
        {
            SetForwardedHeader(outgoing, FurionDefaults.PluginChannelTokenHeader, channelToken);
        }

        SetForwardedHeader(outgoing, "X-Forwarded-Prefix", publicPrefix.Length == 0 ? "/" : publicPrefix);
        SetForwardedHeader(outgoing, "X-Forwarded-Proto", request.Scheme);
        if (request.Host.HasValue)
        {
            SetForwardedHeader(outgoing, "X-Forwarded-Host", request.Host.Value!);
        }

        if (context.Connection.RemoteIpAddress is { } remoteAddress)
        {
            SetForwardedHeader(outgoing, "X-Forwarded-For", remoteAddress.ToString());
        }

        var mayHaveBody = HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method) ||
                          HttpMethods.IsPatch(request.Method);
        outgoing.Content = request.Body.CanRead &&
                           (request.ContentLength is > 0 || (mayHaveBody && request.ContentLength is null or >= 0))
            ? new StreamContent(new FurionProxyRequestBodyStream(request.Body))
            : null;
        if (outgoing.Content is not null && request.ContentLength is >= 0)
        {
            outgoing.Content.Headers.ContentLength = request.ContentLength;
        }

        if (outgoing.Content is not null && !string.IsNullOrEmpty(request.ContentType))
        {
            outgoing.Content.Headers.TryAddWithoutValidation(HeaderNames.ContentType, request.ContentType);
        }

        var client = httpClientFactory.CreateClient(FurionExternalProcessProxyDefaults.HttpClientName);
        client.Timeout = Timeout.InfiniteTimeSpan;
        HttpResponseMessage? response = null;
        using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        headerTimeout.CancelAfter(_forwardTimeout);
        try
        {
            response = await client.SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, headerTimeout.Token);
        }
        catch (TaskCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            if (!context.Response.HasStarted)
            {
                await FurionProblemResponse.WriteAsync(
                    context,
                    StatusCodes.Status504GatewayTimeout,
                    FurionDefaults.PluginProcessProxyTimeoutCode,
                    "Gateway Timeout",
                    "The plugin process did not return response headers within the invocation timeout.",
                    cancellationToken: context.RequestAborted).ConfigureAwait(false);
            }

            return;
        }
        catch (Exception)
        {
            if (!context.Response.HasStarted)
            {
                await FurionProblemResponse.WriteAsync(
                    context,
                    StatusCodes.Status502BadGateway,
                    FurionDefaults.PluginProcessProxyFailedCode,
                    "Bad Gateway",
                    "Forwarding the request to the plugin process failed.",
                    cancellationToken: context.RequestAborted).ConfigureAwait(false);
            }

            return;
        }

        using (response)
        {
            context.Response.StatusCode = (int)response.StatusCode;
            foreach (var header in response.Headers)
            {
                if (s_hopByHopHeaders.Contains(header.Key))
                {
                    continue;
                }

                if (header.Key.Equals(HeaderNames.Location, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.Headers[header.Key] = header.Value.Select(value =>
                    {
                        if (IsAbsoluteHttpLocation(value))
                        {
                            logger.LogWarning(
                                "Proxy for plugin {PluginId} passes through an absolute outgoing Location header: {Location}",
                                pluginId, value);
                        }

                        return RewriteLocation(value, publicPrefix);
                    }).ToArray();
                    continue;
                }

                if (header.Key.Equals(HeaderNames.SetCookie, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.Headers[header.Key] =
                        header.Value.Select(value => RewriteCookiePath(value, cookiePath)).ToArray();
                    continue;
                }

                context.Response.Headers[header.Key] = header.Value.ToArray();
            }

            foreach (var header in response.Content.Headers)
            {
                if (header.Key.Equals(HeaderNames.ContentLength, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                context.Response.Headers[header.Key] = header.Value.ToArray();
            }

            if (response.Content.Headers.ContentLength is { } contentLength
                && response.StatusCode is not (HttpStatusCode.NoContent or HttpStatusCode.NotModified))
            {
                context.Response.ContentLength = contentLength;
            }

            try
            {
                if (!HttpMethods.IsHead(context.Request.Method))
                {
                    await CopyResponseBodyAsync(response, context).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
            {
                context.Abort();
            }
        }
    }

    /// <summary>
    /// 按每次读取的空闲上限复制响应体
    /// </summary>
    /// <remarks>
    /// 数据持续写入的长下载不受总时长限制，连续超过限时没有新数据才断开。
    /// 响应体被活动记录流包装时写入流，其余直接写入响应管道。
    /// </remarks>
    /// <param name="response">子进程响应</param>
    /// <param name="context">HTTP 上下文</param>
    private async Task CopyResponseBodyAsync(HttpResponseMessage response, HttpContext context)
    {
        await using var source =
            await response.Content.ReadAsStreamAsync(context.RequestAborted).ConfigureAwait(false);
        using var bodyTimeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        if (context.Response.Body is FurionActivityStream)
        {
            await CopyResponseToStreamAsync(source, context, bodyTimeout).ConfigureAwait(false);
            return;
        }

        await CopyResponseToWriterAsync(source, context, bodyTimeout).ConfigureAwait(false);
    }

    /// <summary>
    /// 把响应体写入响应管道
    /// </summary>
    /// <param name="source">子进程响应流</param>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="bodyTimeout">读取空闲超时源</param>
    private async Task CopyResponseToWriterAsync(Stream source, HttpContext context, CancellationTokenSource bodyTimeout)
    {
        var writer = context.Response.BodyWriter;
        while (true)
        {
            bodyTimeout.CancelAfter(_forwardTimeout);
            var memory = writer.GetMemory(81920);
            var read = await source.ReadAsync(memory, bodyTimeout.Token).ConfigureAwait(false);
            if (read == 0)
            {
                return;
            }

            writer.Advance(read);
            var flush = await writer.FlushAsync(context.RequestAborted).ConfigureAwait(false);
            if (flush.IsCompleted)
            {
                return;
            }
        }
    }

    /// <summary>
    /// 把响应体写入响应流
    /// </summary>
    /// <param name="source">子进程响应流</param>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="bodyTimeout">读取空闲超时源</param>
    private async Task CopyResponseToStreamAsync(Stream source, HttpContext context, CancellationTokenSource bodyTimeout)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            while (true)
            {
                bodyTimeout.CancelAfter(_forwardTimeout);
                var read = await source.ReadAsync(buffer.AsMemory(), bodyTimeout.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    return;
                }

                await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 把子进程的根视角地址改写为宿主公开地址
    /// </summary>
    /// <remarks>
    /// 绝对地址与非斜杠开头的地址原样放行。
    /// 本地地址补公开前缀，已在前缀内的不重复前置。
    /// 以双斜杠或反斜杠开头的地址收敛为站内路径。
    /// </remarks>
    /// <param name="location">子进程返回的地址</param>
    /// <param name="publicPrefix">宿主公开前缀</param>
    /// <returns>改写后的地址</returns>
    internal static string RewriteLocation(string location, string publicPrefix)
    {
        if (IsAbsoluteHttpLocation(location))
        {
            return location;
        }

        var leadingSeparators = 0;
        while (leadingSeparators < location.Length
               && (location[leadingSeparators] == '/' || location[leadingSeparators] == '\\'))
        {
            leadingSeparators++;
        }

        if (leadingSeparators >= 2 || (leadingSeparators == 1 && location[0] == '\\'))
        {
            location = "/" + location[leadingSeparators..];
        }

        if (!location.StartsWith('/'))
        {
            return location;
        }

        if (publicPrefix.Length == 0)
        {
            return location;
        }

        var end = location.IndexOfAny(['?', '#']);
        var locationPath = end < 0 ? location : location[..end];
        if (string.Equals(locationPath, publicPrefix, StringComparison.Ordinal)
            || locationPath.StartsWith(publicPrefix + "/", StringComparison.Ordinal))
        {
            return location;
        }

        return publicPrefix + location;
    }

    /// <summary>
    /// 把响应 Cookie 路径限定到公开前缀
    /// </summary>
    /// <remarks>
    /// 有效 Path 一律收敛到插件公开前缀，未声明 Path 时追加。
    /// Domain 属性一律移除，Cookie 只保留在宿主当前域名下。
    /// 以 __Host- 或 __Secure- 开头的 Cookie 原样放行。
    /// </remarks>
    /// <param name="cookie">响应 Set-Cookie 值</param>
    /// <param name="publicPrefix">宿主公开前缀</param>
    /// <returns>改写后的 Set-Cookie 值</returns>
    internal static string RewriteCookiePath(string cookie, string publicPrefix)
    {
        if (IsBrowserConstrainedCookie(cookie))
        {
            return cookie;
        }

        var segments = SplitCookieSegments(cookie);
        var hasPathAttribute = false;
        for (var index = 0; index < segments.Count; index++)
        {
            var equals = segments[index].IndexOf('=');
            var name = (equals < 0 ? segments[index] : segments[index][..equals]).Trim();
            if (name.Equals("Domain", StringComparison.OrdinalIgnoreCase))
            {
                segments.RemoveAt(index);
                index--;
                continue;
            }

            if (!name.Equals("Path", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            hasPathAttribute = true;
            if (equals < 0 || segments[index][(equals + 1)..].TrimStart().StartsWith('"'))
            {
                continue;
            }

            var path = segments[index][(equals + 1)..].Trim();
            var prefix = publicPrefix.TrimEnd('/');
            if (prefix.Length == 0)
            {
                segments[index] = "Path=/";
                continue;
            }

            var alreadyScoped = path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                                || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
            segments[index] = "Path=" + (string.IsNullOrEmpty(path) || path == "/"
                ? prefix
                : alreadyScoped
                    ? path
                    : prefix + "/" + path.TrimStart('/'));
        }

        if (!hasPathAttribute)
        {
            var prefix = publicPrefix.TrimEnd('/');
            segments.Add(" Path=" + (prefix.Length == 0 ? "/" : prefix));
        }

        return string.Join(';', segments);
    }

    /// <summary>
    /// 按分号切分 Set-Cookie 段
    /// </summary>
    /// <param name="cookie">响应 Set-Cookie 值</param>
    /// <returns>按出现顺序排列的段</returns>
    private static List<string> SplitCookieSegments(string cookie)
    {
        var segments = new List<string>();
        var start = 0;
        var inQuotes = false;
        for (var index = 0; index < cookie.Length; index++)
        {
            var current = cookie[index];
            switch (current)
            {
                case '"':
                    inQuotes = !inQuotes;
                    continue;
                case ';' when !inQuotes:
                    segments.Add(cookie[start..index]);
                    start = index + 1;
                    break;
            }
        }

        segments.Add(cookie[start..]);
        return segments;
    }

    /// <summary>
    /// 判断 Cookie 是否受浏览器前缀约束
    /// </summary>
    /// <remarks>
    /// __Host- 要求 Path 为根且不带 Domain。
    /// __Secure- 要求安全传输，改写后浏览器都会拒收。
    /// </remarks>
    /// <param name="cookie">响应 Set-Cookie 值</param>
    /// <returns>受浏览器前缀约束时返回真</returns>
    private static bool IsBrowserConstrainedCookie(string cookie) =>
        cookie.StartsWith("__Host-", StringComparison.Ordinal) ||
        cookie.StartsWith("__Secure-", StringComparison.Ordinal);

    /// <summary>
    /// 判断是否为绝对 http 地址
    /// </summary>
    /// <param name="location">待判定地址</param>
    /// <returns>是绝对地址时返回真</returns>
    private static bool IsAbsoluteHttpLocation(string location) =>
        location.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || location.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 判定请求头不得转发给插件子进程
    /// </summary>
    /// <remarks>
    /// 逐跳头由本次连接自行维护，转发会让上游按错误连接语义解析。
    /// 转发前缀类头由宿主断定，客户端自带会让上游按伪造的前缀或来源解析。
    /// </remarks>
    /// <param name="name">请求头名</param>
    /// <returns>不得转发时返回真</returns>
    private static bool IsUntrustedRequestHeader(string name) =>
        name.Equals(HeaderNames.Host, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.Connection, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.KeepAlive, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.TransferEncoding, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.Upgrade, StringComparison.OrdinalIgnoreCase)
        || name.Equals("TE", StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.Trailer, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.ProxyAuthorization, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.ProxyConnection, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.ContentLength, StringComparison.OrdinalIgnoreCase)
        || name.Equals(HeaderNames.ContentType, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 覆盖写入转发头
    /// </summary>
    /// <param name="request">出站请求</param>
    /// <param name="name">头名</param>
    /// <param name="value">头值</param>
    private static void SetForwardedHeader(HttpRequestMessage request, string name, string value)
    {
        request.Headers.Remove(name);
        request.Headers.TryAddWithoutValidation(name, value);
    }
}
