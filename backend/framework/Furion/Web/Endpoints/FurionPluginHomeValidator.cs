// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;

namespace Furion.Web.Endpoints;

/// <summary>
/// 激活期校验插件根地址落点
/// </summary>
/// <remarks>
/// 落点解析不出来时插件启用失败。
/// 未声明落点但有多个来源回答根地址时启用失败。
/// 进程型插件的目标由子进程提供，不做存在性校验。
/// </remarks>
internal static class FurionPluginHomeValidator
{
    /// <summary>
    /// 描述符里的插件标识键
    /// </summary>
    private const string PluginRouteValueKey = "pluginId";

    /// <summary>
    /// 校验插件根地址落点
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="services">服务提供器</param>
    /// <param name="endpoints">插件端点数据源</param>
    /// <returns>失败说明，通过时为空</returns>
    /// <exception cref="ArgumentNullException">记录、前缀、服务提供器或数据源为 null 时抛出</exception>
    /// <exception cref="ArgumentException">前缀为空或只含空白时抛出</exception>
    internal static string? Validate(FurionPluginRecord record, string routePrefix, IServiceProvider services,
        FurionPluginEndpointDataSource endpoints)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(routePrefix);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(endpoints);

        var manifest = record.Manifest;
        if (manifest.Home is not { Length: > 0 } home)
        {
            return FindRootConflict(record, routePrefix, services, endpoints);
        }

        var body = home.Trim('/');
        if (!FurionPluginHomeResolver.IsPlainTarget(body))
        {
            return "the home path must be a plain path without braces or whitespace";
        }

        var prefixBody = manifest.GetPublicPrefixBody(routePrefix);
        if (body.StartsWith(prefixBody + "/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(body, prefixBody, StringComparison.OrdinalIgnoreCase))
        {
            return "it already carries the plugin mount prefix";
        }

        if (manifest.Shape is FurionPluginShape.Process)
        {
            return null;
        }

        var target = "/" + prefixBody + "/" + body;
        if (manifest.Frontend is { } frontend && FurionPluginHomeResolver.TryResolveStaticFile(record.InstallPath, frontend, body))
        {
            return null;
        }

        return MatchesEndpoint(record.PluginId, services, endpoints, target)
            ? null
            : $"'{target}' is not an endpoint or static file of this plugin";
    }

    /// <summary>
    /// 检测多个来源占用根地址
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="services">服务提供器</param>
    /// <param name="endpoints">插件端点数据源</param>
    /// <returns>冲突说明，无冲突时为空</returns>
    private static string? FindRootConflict(FurionPluginRecord record, string routePrefix, IServiceProvider services,
        FurionPluginEndpointDataSource endpoints)
    {
        var root = "/" + record.Manifest.GetPublicPrefixBody(routePrefix);
        var owners = new List<string>();
        foreach (var declaration in record.Manifest.Endpoints)
        {
            var template = root + "/" + declaration.Path.Trim('/');
            if (string.Equals(FurionRouteTemplateNormalizer.Normalize(template),
                    FurionRouteTemplateNormalizer.Normalize(root), StringComparison.OrdinalIgnoreCase))
            {
                owners.Add("declarative endpoint " + declaration.Method + " " + declaration.Path);
            }
        }

        foreach (var template in ReadPluginTemplates(record.PluginId, services, endpoints))
        {
            if (!string.Equals(FurionRouteTemplateNormalizer.Normalize(template),
                    FurionRouteTemplateNormalizer.Normalize(root), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            owners.Add(template);
        }

        return owners.Count > 1 ? $"{owners[0]} and {owners[1]} both answer the plugin root" : null;
    }

    /// <summary>
    /// 判断目标是否命中插件端点
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="services">服务提供器</param>
    /// <param name="endpoints">插件端点数据源</param>
    /// <param name="target">绝对路径</param>
    /// <returns>命中返回真</returns>
    private static bool MatchesEndpoint(string pluginId, IServiceProvider services,
        FurionPluginEndpointDataSource endpoints, string target)
    {
        var path = new PathString(target);
        foreach (var template in ReadPluginTemplates(pluginId, services, endpoints))
        {
            if (new TemplateMatcher(TemplateParser.Parse(template), new RouteValueDictionary()).TryMatch(path,
                    new RouteValueDictionary()))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 读取插件全部端点模板
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="services">服务提供器</param>
    /// <param name="endpoints">插件端点数据源</param>
    /// <returns>路由模板集合</returns>
    private static List<string> ReadPluginTemplates(string pluginId, IServiceProvider services,
        FurionPluginEndpointDataSource endpoints)
    {
        var templates = new List<string>();
        foreach (var endpoint in endpoints.Endpoints)
        {
            if (endpoint is RouteEndpoint route
                && route.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { } metadata
                && string.Equals(metadata.PluginId, pluginId, StringComparison.Ordinal)
                && route.RoutePattern.RawText is { Length: > 0 } template)
            {
                templates.Add(template);
            }
        }

        foreach (var descriptor in ReadDescriptors(services))
        {
            if (string.Equals(PluginIdOf(descriptor.RouteValues), pluginId, StringComparison.Ordinal)
                && descriptor.AttributeRouteInfo?.Template is { Length: > 0 } descriptorTemplate)
            {
                templates.Add(descriptorTemplate);
            }
        }

        return templates;
    }

    /// <summary>
    /// 读取动作描述符
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <returns>动作描述符集合</returns>
    private static IReadOnlyList<ActionDescriptor> ReadDescriptors(IServiceProvider services)
    {
        var provider = services.GetService<IActionDescriptorCollectionProvider>();
        return provider is null ? [] : provider.ActionDescriptors.Items;
    }

    /// <summary>
    /// 取描述符归属的插件标识
    /// </summary>
    /// <param name="routeValues">路由值</param>
    /// <returns>插件标识，取不到时为空</returns>
    private static string? PluginIdOf(IDictionary<string, string?> routeValues) =>
        routeValues.TryGetValue(PluginRouteValueKey, out var value) ? value as string : null;
}
