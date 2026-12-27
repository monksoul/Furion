// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Microsoft.Net.Http.Headers;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件前端静态资源的缓存策略
/// </summary>
/// <remarks>
/// 插件在清单的 <c>frontend.cachePolicy</c> 声明缓存策略，宿主静态文件管道按声明写响应头。
/// 未声明或声明 <c>default</c> 时保持原生静态文件缓存行为。
/// </remarks>
internal static class FurionFrontendCachePolicy
{
    /// <summary>
    /// 禁止缓存时写入的响应头值
    /// </summary>
    private const string NoStoreCacheControl = "no-store, no-cache, must-revalidate, max-age=0";

    /// <summary>
    /// 判断请求是否命中禁止缓存的插件前端
    /// </summary>
    /// <remarks>
    /// 统一路由前缀下的管理控制台前端与普通插件前端都参与判定。
    /// 前缀外的请求不禁止缓存。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="registry">插件注册中心</param>
    /// <returns>命中禁止缓存的插件前端时为真</returns>
    /// <exception cref="ArgumentNullException">请求、注册中心或统一路由前缀为空时抛出</exception>
    /// <exception cref="ArgumentException">统一路由前缀为空或只含空白时抛出</exception>
    public static bool ShouldApplyNoStore(HttpRequest request, string routePrefix, IFurionPluginRegistry registry)
        => ShouldApplyNoStore(ResolveRecord(request, routePrefix, registry));

    /// <summary>
    /// 判断插件记录是否声明禁止缓存
    /// </summary>
    /// <param name="record">插件记录，空表示无归属</param>
    /// <returns>声明禁止缓存时为真</returns>
    public static bool ShouldApplyNoStore(FurionPluginRecord? record)
        => record?.Manifest.Frontend is { CachePolicy: { Length: > 0 } policy }
           && string.Equals(policy, FurionPluginFrontend.NoStoreCachePolicy, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 写入禁止缓存响应头
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <exception cref="ArgumentNullException">响应为空时抛出</exception>
    public static void ApplyNoStore(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers[HeaderNames.CacheControl] = NoStoreCacheControl;
        response.Headers[HeaderNames.Pragma] = "no-cache";
        response.Headers[HeaderNames.Expires] = "0";
    }

    /// <summary>
    /// 解析统一路由前缀下请求归属的插件记录
    /// </summary>
    /// <remarks>
    /// 前缀内的请求按首段插件标识找普通插件前端，找不到时归管理控制台。
    /// 前缀外的请求返回空。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="registry">插件注册中心</param>
    /// <returns>归属插件记录，无法归属时为空</returns>
    /// <exception cref="ArgumentNullException">请求、注册中心或统一路由前缀为空时抛出</exception>
    /// <exception cref="ArgumentException">统一路由前缀为空或只含空白时抛出</exception>
    private static FurionPluginRecord? ResolveRecord(HttpRequest request, string routePrefix, IFurionPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentException.ThrowIfNullOrWhiteSpace(routePrefix);

        var path = request.Path.Value;
        if (string.IsNullOrEmpty(path))
        {
            return registry.FindActiveAdminMount();
        }

        var prefix = routePrefix.AsSpan().TrimEnd('/');
        var pathSpan = path.AsSpan();
        if (!pathSpan.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || pathSpan.Length <= prefix.Length
            || pathSpan[prefix.Length] != '/')
        {
            return null;
        }

        var relative = pathSpan[(prefix.Length + 1)..].Trim('/');
        if (relative.IsEmpty)
        {
            return registry.FindActiveAdminMount();
        }

        var slash = relative.IndexOf('/');
        var firstSegment = (slash < 0 ? relative : relative[..slash]).ToString();
        var record = registry.FindActive(firstSegment);
        return record?.Manifest.MountAt is FurionPluginMountSlot.Plugin
            ? record
            : registry.FindActiveAdminMount();
    }
}
