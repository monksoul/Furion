// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Furion.Web.Endpoints;

/// <summary>
/// 根槽端点与宿主已有端点查重
/// </summary>
/// <remarks>
/// 只校验带根槽归属的插件端点，宿主自身的重复路由不检查。
/// 同一插件的端点不参与比较。
/// </remarks>
internal static class FurionRootRouteConflictValidator
{
    /// <summary>
    /// 校验根槽端点冲突
    /// </summary>
    /// <param name="sources">路由数据源</param>
    /// <exception cref="ArgumentNullException">路由数据源为空时抛出</exception>
    /// <exception cref="FurionPluginRouteMappingException">根槽端点与宿主或其他根槽端点冲突时抛出</exception>
    public static void Validate(IEnumerable<EndpointDataSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var endpoints = sources.SelectMany(static source => source.Endpoints).OfType<RouteEndpoint>().ToArray();
        foreach (var root in endpoints)
        {
            if (root.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { Mount: FurionPluginMountSlot.Root } rootMetadata)
            {
                continue;
            }

            var rootMethods = Methods(root);
            foreach (var other in endpoints)
            {
                if (ReferenceEquals(root, other))
                {
                    continue;
                }

                var otherMetadata = other.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
                if (otherMetadata is not null && string.Equals(otherMetadata.PluginId, rootMetadata.PluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!PatternEquals(root.RoutePattern, other.RoutePattern) || !MethodsOverlap(rootMethods, Methods(other)))
                {
                    continue;
                }

                throw new FurionPluginRouteMappingException($"Root-frontend endpoint '{root.DisplayName ?? root.RoutePattern.RawText}' of plugin '{rootMetadata.PluginId}' maps '{root.RoutePattern.RawText}', which conflicts with the endpoint '{other.DisplayName ?? other.RoutePattern.RawText}' already registered at the host root.");
            }
        }
    }

    /// <summary>
    /// 读取端点方法集合
    /// </summary>
    /// <param name="endpoint">端点</param>
    /// <returns>方法集合，空表示匹配任意谓词</returns>
    private static IReadOnlyList<string>? Methods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: > 0 } methods ? methods : null;

    /// <summary>
    /// 判定两个方法集合是否相交
    /// </summary>
    /// <param name="left">左方法集合，空表示任意谓词</param>
    /// <param name="right">右方法集合，空表示任意谓词</param>
    /// <returns>相交返回真</returns>
    private static bool MethodsOverlap(IReadOnlyList<string>? left, IReadOnlyList<string>? right) =>
        left is null || right is null || left.Any(method => right.Contains(method, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// 判定两个路由模板是否相同
    /// </summary>
    /// <param name="left">左模板</param>
    /// <param name="right">右模板</param>
    /// <returns>相同返回真</returns>
    private static bool PatternEquals(RoutePattern left, RoutePattern right)
    {
        var leftText = FurionRouteTemplateNormalizer.Normalize(left.RawText);
        var rightText = FurionRouteTemplateNormalizer.Normalize(right.RawText);
        return !string.IsNullOrEmpty(leftText)
            && !string.IsNullOrEmpty(rightText)
            && string.Equals(leftText, rightText, StringComparison.OrdinalIgnoreCase);
    }
}
