// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;

namespace Furion.Web.Endpoints;

/// <summary>
/// 解析插件根地址的默认落点
/// </summary>
/// <remarks>
/// 清单声明 <c>home</c> 时把根地址解析到插件内该路径。
/// 目标必须落在本插件内部，取不到视为未解析。
/// 进程型插件的目标由子进程提供，宿主不做存在性校验。
/// </remarks>
internal static class FurionPluginHomeResolver
{
    /// <summary>
    /// 解析插件根地址的目标
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="table">根路由数据源快照</param>
    /// <param name="target">绝对路径，未解析时为空</param>
    /// <returns>解析成功返回真</returns>
    /// <exception cref="ArgumentNullException">记录、前缀或快照为 null 时抛出</exception>
    /// <exception cref="ArgumentException">前缀为空或只含空白时抛出</exception>
    internal static bool TryResolve(FurionPluginRecord record, string routePrefix, FurionRootRouteTable table,
        out string target)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(routePrefix);
        ArgumentNullException.ThrowIfNull(table);

        target = string.Empty;
        if (record.Manifest.Home is not { Length: > 0 } home)
        {
            return false;
        }

        if (record.Manifest.MountAt is not FurionPluginMountSlot.Plugin)
        {
            return false;
        }

        var body = home.Trim('/');
        if (!IsPlainTarget(body))
        {
            return false;
        }

        var prefixBody = record.Manifest.GetPublicPrefixBody(routePrefix);
        target = "/" + prefixBody + "/" + body;

        if (record.Manifest.Shape is FurionPluginShape.Process)
        {
            return true;
        }

        if (record.Manifest.Frontend is { } frontend
            && TryResolveStaticFile(record.InstallPath, frontend, body))
        {
            return true;
        }

        return TryResolveEndpoint(table.Sources, record.PluginId, target);
    }

    /// <summary>
    /// 判断落点是否为纯路径
    /// </summary>
    /// <remarks>
    /// 纯路径不含空白、路由占位符与反斜杠。
    /// 含父级穿越段的落点不返回真。
    /// </remarks>
    /// <param name="body">去掉首尾斜杠的落点</param>
    /// <returns>是纯路径时返回真</returns>
    internal static bool IsPlainTarget(string body)
    {
        if (body.Length == 0)
        {
            return false;
        }

        foreach (var character in body)
        {
            if (char.IsWhiteSpace(character) || character is '{' or '}' or '\\')
            {
                return false;
            }
        }

        if (body.Split('/').Any(static segment => segment is "." or ".."))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// 判断目标是否命中插件静态文件
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="frontend">前端声明</param>
    /// <param name="body">去掉前导斜杠的目标路径</param>
    /// <returns>文件存在返回真</returns>
    internal static bool TryResolveStaticFile(string installPath, FurionPluginFrontend frontend, string body)
    {
        if (string.IsNullOrWhiteSpace(installPath) || string.IsNullOrWhiteSpace(frontend.Path))
        {
            return false;
        }

        var candidates = new List<string> { body };
        var basePath = frontend.BasePath?.Trim('/');
        if (!string.IsNullOrEmpty(basePath)
            && body.StartsWith(basePath + "/", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(body[(basePath.Length + 1)..]);
        }

        var root = Path.GetFullPath(installPath);
        foreach (var candidate in candidates)
        {
            var relative = candidate.Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(root, frontend.Path.Replace('\\', '/'), relative));
            if (!FurionPluginPaths.IsWithin(root, fullPath))
            {
                continue;
            }

            if (File.Exists(fullPath))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断目标是否命中插件端点
    /// </summary>
    /// <param name="sources">路由数据源</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="target">解析出的绝对路径</param>
    /// <returns>命中返回真</returns>
    private static bool TryResolveEndpoint(IReadOnlyList<EndpointDataSource> sources, string pluginId, string target)
    {
        var path = new PathString(target);
        foreach (var source in sources)
        {
            foreach (var endpoint in source.Endpoints)
            {
                if (endpoint is not RouteEndpoint route
                    || route.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { } metadata
                    || !string.Equals(metadata.PluginId, pluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                var template = route.RoutePattern.RawText;
                if (string.IsNullOrEmpty(template))
                {
                    continue;
                }

                var matcher = new TemplateMatcher(TemplateParser.Parse(template), new RouteValueDictionary());
                if (matcher.TryMatch(path, new RouteValueDictionary()))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
