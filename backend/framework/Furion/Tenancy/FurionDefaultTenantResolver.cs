// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tenancy;

/// <summary>
/// 默认租户解析器
/// </summary>
/// <remarks>
/// 按用户声明、请求头、子域的顺序查找，第一个非空的来源胜出。
/// 请求头来源默认关闭，配置租户请求头名后才启用，默认只采纳已认证请求。
/// 自定义解析器在 <c>AddFurion</c> 之前注册即可整体接管。
/// </remarks>
/// <param name="options">租户解析选项</param>
/// <param name="logger">日志记录器，默认空时不写日志</param>
/// <param name="timeProvider">时钟，默认系统时钟</param>
/// <exception cref="ArgumentNullException">选项为空时抛出</exception>
internal sealed class FurionDefaultTenantResolver(IOptions<FurionTenantOptions> options, ILogger<FurionDefaultTenantResolver>? logger = null, TimeProvider? timeProvider = null) : IFurionTenantResolver
{
    /// <summary>
    /// 租户解析选项
    /// </summary>
    private readonly FurionTenantOptions _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;

    /// <summary>
    /// 匿名租户头告警的最小输出间隔，30 秒
    /// </summary>
    private static readonly TimeSpan s_anonymousHeaderWarningWindow = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 最近一次输出匿名租户头告警的时刻
    /// </summary>
    private long _lastAnonymousHeaderWarningTicks;

    /// <summary>
    /// 未认证请求携带租户头的告警累计数
    /// </summary>
    private long _anonymousHeaderWarnings;

    /// <summary>
    /// 未认证请求携带租户头的告警累计数
    /// </summary>
    /// <remarks>
    /// 供诊断与测试读取。
    /// </remarks>
    internal long AnonymousHeaderWarnings => Interlocked.Read(ref _anonymousHeaderWarnings);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    /// <exception cref="FurionTenantException">租户标识语法不合法时抛出</exception>
    public ValueTask<FurionTenantIdentity?> ResolveAsync(FurionTenantResolveContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var httpContext = context.HttpContext;

        if (!string.IsNullOrWhiteSpace(_options.ClaimType) && httpContext.User.FindFirst(_options.ClaimType) is { } claim && !string.IsNullOrWhiteSpace(claim.Value))
        {
            return new ValueTask<FurionTenantIdentity?>(new FurionTenantIdentity(claim.Value));
        }

        if (!string.IsNullOrWhiteSpace(_options.HeaderName) && httpContext.Request.Headers.TryGetValue(_options.HeaderName, out var values) && !StringValues.IsNullOrEmpty(values))
        {
            var header = values.ToString();
            if (!string.IsNullOrWhiteSpace(header))
            {
                if (!IsAuthenticated(httpContext) && !_options.AllowUnauthenticatedHeader)
                {
                    Interlocked.Increment(ref _anonymousHeaderWarnings);
                    if (ShouldWriteAnonymousHeaderWarning())
                    {
                        logger?.LogWarning("Anonymous request carried tenant header '{TenantHeader}' without an authenticated identity; the header is ignored. Enable FurionTenantOptions.AllowUnauthenticatedHeader only when a trusted gateway strips it.", FurionSecurityAudit.Sanitize(header));
                    }
                }
                else
                {
                    return new ValueTask<FurionTenantIdentity?>(new FurionTenantIdentity(header));
                }
            }
        }

        if (_options.EnableSubdomainResolution && ResolveSubdomain(httpContext.Request.Host.Host) is { } subdomain)
        {
            return new ValueTask<FurionTenantIdentity?>(new FurionTenantIdentity(subdomain));
        }

        return new ValueTask<FurionTenantIdentity?>((FurionTenantIdentity?)null);
    }

    /// <summary>
    /// 判断本次匿名租户头告警是否应输出
    /// </summary>
    /// <returns>窗口已过或首次告警时返回真</returns>
    private bool ShouldWriteAnonymousHeaderWarning()
    {
        var now = _timeProvider.GetUtcNow().UtcTicks;
        var last = Interlocked.Read(ref _lastAnonymousHeaderWarningTicks);
        if (last != 0 && now - last < s_anonymousHeaderWarningWindow.Ticks)
        {
            return false;
        }

        return Interlocked.CompareExchange(ref _lastAnonymousHeaderWarningTicks, now, last) == last;
    }

    /// <summary>
    /// 判断请求是否已认证
    /// </summary>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <returns>是否已认证</returns>
    private static bool IsAuthenticated(HttpContext httpContext) =>
        httpContext.User.Identity?.IsAuthenticated == true;

    /// <summary>
    /// 解析子域租户
    /// </summary>
    /// <remarks>
    /// 只有三级及以上标签的主机名才解析子域，IP 主机名不解析。
    /// </remarks>
    /// <param name="host">主机名</param>
    /// <returns>子域标签，非子域主机时为空</returns>
    private static string? ResolveSubdomain(string host)
    {
        if (host.Length == 0 || IPAddress.TryParse(host, out _))
        {
            return null;
        }

        var separator = host.IndexOf('.');
        return separator > 0 && host.IndexOf('.', separator + 1) > 0 ? host[..separator] : null;
    }
}
