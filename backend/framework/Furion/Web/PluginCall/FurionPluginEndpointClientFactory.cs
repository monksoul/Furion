// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件端点调用客户端工厂
/// </summary>
/// <remarks>
/// 按调用方插件标识创建端点调用客户端。
/// </remarks>
internal sealed class FurionPluginEndpointClientFactory
{
    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// HTTP 客户端工厂
    /// </summary>
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// 单次调用超时
    /// </summary>
    private readonly TimeSpan _timeout;

    /// <summary>
    /// 宿主服务器，空表示无服务器或无地址特征
    /// </summary>
    private readonly IServer? _server;

    /// <summary>
    /// 配置回退基地址
    /// </summary>
    private readonly string _configuredBaseUrl;

    /// <summary>
    /// 插件调用密钥
    /// </summary>
    private readonly FurionPluginCallKey _key;

    /// <summary>
    /// 调用链深度
    /// </summary>
    private readonly FurionPluginCallDepth _depth;

    /// <summary>
    /// 租户上下文
    /// </summary>
    private readonly IFurionTenant _tenant;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 请求体字节上限
    /// </summary>
    private readonly long _maxBodyBytes;

    /// <summary>
    /// 响应体字节上限
    /// </summary>
    private readonly long _maxResponseBytes;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginEndpointClientFactory> _logger;

    /// <summary>
    /// 回退基址告警是否已发过
    /// </summary>
    private int _fallbackWarned;

    /// <summary>
    /// 非回环基址告警是否已发过
    /// </summary>
    private int _nonLoopbackWarned;

    /// <summary>
    /// 初始化插件端点调用客户端工厂
    /// </summary>
    /// <param name="registry">插件注册中心，解析目标插件公开前缀</param>
    /// <param name="httpClientFactory">HTTP 客户端工厂</param>
    /// <param name="server">宿主服务器，可为空，空时基地址用配置值</param>
    /// <param name="options">大脑配置选项</param>
    /// <param name="key">插件调用密钥</param>
    /// <param name="depth">调用链深度</param>
    /// <param name="tenant">租户上下文</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">任一必需依赖为空时抛出</exception>
    public FurionPluginEndpointClientFactory(
        IFurionPluginRegistry registry,
        IHttpClientFactory httpClientFactory,
        IServer? server,
        FurionOptions options,
        FurionPluginCallKey key,
        FurionPluginCallDepth depth,
        IFurionTenant tenant,
        TimeProvider timeProvider,
        ILogger<FurionPluginEndpointClientFactory> logger)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(depth);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _registry = registry;
        _routePrefix = options.RoutePrefix;
        _httpClientFactory = httpClientFactory;
        _timeout = options.PluginCall.EndpointClientTimeout;
        _server = server;
        _configuredBaseUrl = options.PluginCall.EndpointClientBaseUrl;
        _key = key;
        _depth = depth;
        _tenant = tenant;
        _timeProvider = timeProvider;
        _maxBodyBytes = options.PluginCall.EndpointClientMaxBodyBytes;
        _maxResponseBytes = options.PluginCall.EndpointClientMaxResponseBytes;
        _logger = logger;
    }

    /// <summary>
    /// 创建归属指定调用方插件的端点客户端
    /// </summary>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <returns>插件端点调用客户端</returns>
    /// <exception cref="ArgumentNullException">调用方插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">调用方插件标识为空或只含空白时抛出</exception>
    public IFurionPluginEndpointClient Create(string callerPluginId)
    {
        var baseUrl = ResolveBaseUrl(_server, _configuredBaseUrl);
        WarnIfFellBackToConfigured(baseUrl);
        WarnIfNonLoopback(baseUrl);
        var httpClient = _httpClientFactory.CreateClient(FurionDefaults.PluginEndpointClientName);
        httpClient.Timeout = _timeout;
        httpClient.MaxResponseContentBufferSize = _maxResponseBytes;
        return new FurionPluginEndpointClient(ResolvePrefixBody, callerPluginId, baseUrl, httpClient, _key, _depth, _tenant, _timeProvider, _maxBodyBytes, _maxResponseBytes);
    }

    /// <summary>
    /// 解析目标插件公开路由前缀体
    /// </summary>
    /// <remarks>
    /// 前端基路径不进入后端调用前缀。
    /// </remarks>
    /// <param name="pluginId">目标插件标识</param>
    /// <returns>不含前导斜杠的前缀体，根前端槽为空串</returns>
    private string ResolvePrefixBody(string pluginId) =>
        _registry.FindActive(pluginId)?.Manifest.GetPublicPrefixBody(_routePrefix)
            ?? _routePrefix.TrimStart('/') + "/" + pluginId;

    /// <summary>
    /// 解析插件 HTTP 调用基地址
    /// </summary>
    /// <remarks>
    /// 优先回环监听，其次通配监听换成的回环地址，最后其他 http 监听。
    /// 都没有可用地址时回落配置基址。
    /// </remarks>
    /// <param name="server">宿主服务器，空表示未启动或无地址特征</param>
    /// <param name="configuredBaseUrl">配置回退基地址</param>
    /// <returns>基地址</returns>
    internal static string ResolveBaseUrl(IServer? server, string configuredBaseUrl)
    {
        var addresses = server?.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is null || addresses.Count == 0)
        {
            return configuredBaseUrl;
        }

        string? loopback = null;
        string? wildcardLoopback = null;
        string? concrete = null;

        foreach (var raw in addresses)
        {
            if (string.IsNullOrWhiteSpace(raw)
                || !raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || !TryParseHttpAuthority(raw, out var host, out var port))
            {
                continue;
            }

            if (IsLoopbackHost(host))
            {
                loopback ??= raw.TrimEnd('/');
            }
            else if (IsWildcardHost(host))
            {
                wildcardLoopback ??= "http://" + FurionLoopbackAddress.Authority(port);
            }
            else
            {
                concrete ??= raw.TrimEnd('/');
            }
        }

        return loopback ?? wildcardLoopback ?? concrete ?? configuredBaseUrl;
    }

    /// <summary>
    /// 非回环基址只告警一次
    /// </summary>
    /// <remarks>
    /// 插件互调默认连本机回环地址。
    /// 宿主显式选到非回环地址时记录一次启动告警。
    /// </remarks>
    /// <param name="baseUrl">选中的基地址</param>
    private void WarnIfNonLoopback(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || FurionLoopbackAddress.IsLoopbackHost(uri.Host))
        {
            return;
        }

        if (Interlocked.Exchange(ref _nonLoopbackWarned, 1) == 0)
        {
            _logger.LogWarning(
                "The plugin endpoint client base address {BaseUrl} is not a loopback address. Plugin-to-plugin calls are expected to stay on the local machine; verify this is intentional.",
                baseUrl);
        }
    }

    /// <summary>
    /// 回落配置基址时告警一次
    /// </summary>
    /// <param name="baseUrl">解析出的基地址</param>
    private void WarnIfFellBackToConfigured(string baseUrl)
    {
        if (!string.Equals(baseUrl, _configuredBaseUrl, StringComparison.Ordinal)
            || Volatile.Read(ref _fallbackWarned) == 1
            || _server?.Features.Get<IServerAddressesFeature>()?.Addresses is not { Count: > 0 })
        {
            return;
        }

        if (Interlocked.Exchange(ref _fallbackWarned, 1) == 0)
        {
            _logger.LogWarning("No loopback HTTP listen address was found for plugin interop; fell back to the configured base URL {BaseUrl}. Plugin-to-plugin calls may leave the loopback or fail; set PluginCall.EndpointClientBaseUrl explicitly.", baseUrl);
        }
    }

    /// <summary>
    /// 解析 http 监听地址的主机与端口
    /// </summary>
    /// <param name="raw">监听地址原文</param>
    /// <param name="host">解析出的主机，IPv6 保留方括号</param>
    /// <param name="port">解析出的端口，缺省为 0</param>
    /// <returns>解析成功时返回真</returns>
    private static bool TryParseHttpAuthority(string raw, out string host, out int port)
    {
        host = string.Empty;
        port = 0;
        var authority = raw["http://".Length..];
        var slash = authority.IndexOf('/');
        if (slash >= 0)
        {
            authority = authority[..slash];
        }

        if (authority.StartsWith('['))
        {
            var close = authority.IndexOf(']');
            if (close < 0)
            {
                return false;
            }

            host = authority[..(close + 1)];
            var rest = authority[(close + 1)..];
            if (rest.StartsWith(':') && int.TryParse(rest[1..], out port))
            {
                return true;
            }

            port = 0;
            return host.Length > 2;
        }

        var colon = authority.LastIndexOf(':');
        if (colon >= 0)
        {
            host = authority[..colon];
            _ = int.TryParse(authority[(colon + 1)..], out port);
        }
        else
        {
            host = authority;
        }

        return host.Length > 0;
    }

    /// <summary>
    /// 判断是否回环主机
    /// </summary>
    /// <param name="host">主机，IPv6 可带方括号</param>
    /// <returns>是回环主机时返回真</returns>
    private static bool IsLoopbackHost(string host)
    {
        var bare = BareHost(host);
        return bare.Equals(FurionLoopbackAddress.Host, StringComparison.OrdinalIgnoreCase)
            || bare.Equals(FurionLoopbackAddress.LocalHost, StringComparison.OrdinalIgnoreCase)
            || bare.Equals("::1", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 判断是否通配主机
    /// </summary>
    /// <param name="host">主机，IPv6 可带方括号</param>
    /// <returns>是通配主机时返回真</returns>
    private static bool IsWildcardHost(string host)
    {
        var bare = BareHost(host);
        return bare.Equals("*", StringComparison.Ordinal)
            || bare.Equals("+", StringComparison.Ordinal)
            || bare.Equals("0.0.0.0", StringComparison.Ordinal)
            || bare.Equals("::", StringComparison.Ordinal);
    }

    /// <summary>
    /// 取 IPv6 方括号内的裸主机名
    /// </summary>
    /// <param name="host">主机，IPv6 可带方括号</param>
    /// <returns>去掉方括号后的主机名</returns>
    private static string BareHost(string host) => host.StartsWith('[') ? host.Trim('[', ']') : host;
}
