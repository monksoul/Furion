// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Endpoints;

/// <summary>
/// 判定路径是否属于平台保留路径
/// </summary>
/// <remarks>
/// 平台保留路径包括统一路由前缀与接口前缀。
/// 固定进程槽在统一路由前缀内，不单独占用根路径。
/// </remarks>
internal static class FurionReservedPathPolicy
{
    /// <summary>
    /// 判断请求路径是否落在平台保留前缀内
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>落在保留前缀内时为真</returns>
    /// <exception cref="ArgumentNullException">路由前缀为空时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀为空或只含空白时抛出</exception>
    public static bool IsPlatformPath(PathString path, string routePrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(routePrefix);
        return path.StartsWithSegments(new PathString(routePrefix))
            || path.StartsWithSegments(new PathString(FurionDefaults.ApiRoutePrefix));
    }

    /// <summary>
    /// 判断相对路径是否落在平台保留前缀内
    /// </summary>
    /// <param name="relativePath">相对路径，带不带起始斜杠都可以</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>落在保留前缀内时为真</returns>
    /// <exception cref="ArgumentNullException">路由前缀为空时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀为空或只含空白时抛出</exception>
    public static bool IsPlatformPath(string relativePath, string routePrefix)
        => IsPlatformPath(new PathString("/" + relativePath.TrimStart('/')), routePrefix);
}
