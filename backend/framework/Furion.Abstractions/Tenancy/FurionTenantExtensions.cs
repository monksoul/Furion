// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;

namespace Furion.Tenancy;

/// <summary>
/// HTTP 上下文读取当前租户的扩展方法
/// </summary>
/// <remarks>
/// 请求经租户中间件解析成功才有租户，否则读到空值。
/// </remarks>
public static class FurionTenantExtensions
{
    /// <summary>
    /// 读取当前租户
    /// </summary>
    /// <param name="context">当前 HTTP 上下文</param>
    /// <returns>解析出的租户，未解析或无租户时返回空</returns>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    public static FurionTenantIdentity? GetFurionTenant(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Features.Get<IFurionTenantFeature>()?.Tenant;
    }
}
