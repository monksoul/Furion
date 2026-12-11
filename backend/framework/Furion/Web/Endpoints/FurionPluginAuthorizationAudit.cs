// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;

namespace Furion.Web.Endpoints;

/// <summary>
/// 一条没有授权标注的插件端点或 hub
/// </summary>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Description">端点或 hub 的可读描述</param>
internal sealed record FurionPluginAuthorizationGap(string PluginId, string Description);

/// <summary>
/// 收集没有授权标注的插件端点与 hub
/// </summary>
/// <remarks>
/// 只收集带插件归属信息的端点。
/// 已声明授权、显式匿名或已声明权限的端点视为已标注。
/// </remarks>
internal static class FurionPluginAuthorizationAudit
{
    /// <summary>
    /// 从端点集合收集缺口
    /// </summary>
    /// <param name="endpoints">已注册的全部端点</param>
    /// <returns>没有授权标注的插件端点与 hub 清单</returns>
    internal static IReadOnlyList<FurionPluginAuthorizationGap> Collect(IEnumerable<Endpoint> endpoints)
    {
        var gaps = new List<FurionPluginAuthorizationGap>();
        foreach (var endpoint in endpoints)
        {
            var plugin = endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
            var hub = endpoint.Metadata.GetMetadata<HubMetadata>();
            if (plugin is null && hub is null)
            {
                continue;
            }

            if (endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
                || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            {
                continue;
            }

            if (plugin?.Permission is { Length: > 0 } || (hub is not null && HasHubPermission(hub.HubType)))
            {
                continue;
            }

            var description = hub is not null
                ? "hub " + (hub.HubType.FullName ?? hub.HubType.Name)
                : endpoint.DisplayName ?? "endpoint";
            gaps.Add(new FurionPluginAuthorizationGap(plugin?.PluginId ?? "unknown", description));
        }

        return gaps;
    }

    /// <summary>
    /// 判断 hub 类型是否声明了权限
    /// </summary>
    /// <param name="hubType">hub 类型</param>
    /// <returns>声明了权限返回真</returns>
    private static bool HasHubPermission(Type hubType) =>
        hubType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Any(static method => method.GetCustomAttributes(inherit: true).OfType<FurionPermissionAttribute>().Any());
}

/// <summary>
/// 无授权标注的插件端点与 hub 审计
/// </summary>
/// <remarks>
/// 默认只报告，不拦截请求。
/// 配置 <c>Furion:Security:RequirePluginAuthorization</c> 开启后由端点构建阶段统一补授权。
/// </remarks>
/// <param name="endpointSources">已注册的端点数据源</param>
/// <param name="options">大脑配置</param>
/// <param name="lifetime">宿主生命周期</param>
/// <param name="logger">日志记录器</param>
internal sealed class FurionPluginAuthorizationAuditHost(
    IEnumerable<EndpointDataSource> endpointSources,
    FurionOptions options,
    IHostApplicationLifetime lifetime,
    ILogger<FurionPluginAuthorizationAuditHost> logger) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStarted.Register(() => Audit());
        return Task.CompletedTask;
    }

    /// <summary>
    /// 应用启动完成后审计端点授权标注
    /// </summary>
    private void Audit()
    {
        logger.LogDebug(
            "Auditing plugin endpoint authorization defaults; Furion:Security:RequirePluginAuthorization is {RequirePluginAuthorization}.",
            options.Security.RequirePluginAuthorization);
        var gaps = FurionPluginAuthorizationAudit.Collect(endpointSources.SelectMany(static source => source.Endpoints));
        if (gaps.Count == 0)
        {
            logger.LogDebug("Every plugin endpoint and hub is explicitly authorized, anonymous or permission-gated.");
            return;
        }

        foreach (var gap in gaps)
        {
            logger.LogWarning(
                "Plugin {PluginId} exposes {Description} without an authorization annotation; native defaults leave it anonymous unless the host fallback policy requires authorization. Add [Authorize], [AllowAnonymous] or [FurionPermission].",
                gap.PluginId,
                gap.Description);
        }

        logger.LogWarning(
            "{Count} plugin endpoint(s) or hub(s) have no authorization annotation. Set Furion:Security:RequirePluginAuthorization to require login for them.",
            gaps.Count);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
