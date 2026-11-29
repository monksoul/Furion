// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;

namespace Furion.Tenancy;

/// <summary>
/// 租户解析上下文
/// </summary>
/// <remarks>
/// 解析器从这里读取当前请求与服务提供器。
/// </remarks>
public sealed class FurionTenantResolveContext
{
    /// <summary>
    /// 初始化租户解析上下文
    /// </summary>
    /// <param name="httpContext">当前 HTTP 上下文</param>
    /// <param name="services">当前请求的服务提供器</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionTenantResolveContext(HttpContext httpContext, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(services);
        HttpContext = httpContext;
        Services = services;
    }

    /// <summary>
    /// 当前 HTTP 上下文
    /// </summary>
    public HttpContext HttpContext { get; }

    /// <summary>
    /// 当前请求的服务提供器
    /// </summary>
    /// <remarks>
    /// 自定义解析器从服务提供器解析租户库与缓存等服务。
    /// </remarks>
    public IServiceProvider Services { get; }
}
