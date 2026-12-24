// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Plugins.Storage;
using Furion.Web.Authentication;
using Furion.Web.Frontend;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Furion.Web.Endpoints;

/// <summary>
/// 把插件清单里的端点声明编译成路由端点
/// </summary>
/// <remarks>
/// 参数绑定与路径模板写法同宿主 Minimal API。
/// 声明匿名按匿名放行，其余端点一律挂 <see cref="FurionDefaults.FurionPolicyName" /> 策略要求登录。
/// </remarks>
internal static class FurionDeclarativeEndpointFactory
{
    /// <summary>
    /// 编译单条清单端点
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="declaration">端点声明</param>
    /// <param name="assembly">插件程序集，仅处理器端点必填</param>
    /// <param name="services">服务提供器</param>
    /// <param name="installPath">插件安装目录，仅文件端点必填，默认空</param>
    /// <param name="mount">端点挂载槽位，默认普通插件槽</param>
    /// <param name="routePrefix">统一路由前缀，默认 /furion</param>
    /// <returns>路由端点</returns>
    /// <exception cref="ArgumentNullException">归属插件标识或端点必需参数为空时抛出</exception>
    /// <exception cref="ArgumentException">归属插件标识或安装目录为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginRoutePrefixException">声明的路径已经带有挂载前缀时抛出</exception>
    /// <exception cref="FurionPluginEndpointException">路由模板或处理器声明非法、文件路径越出安装目录时抛出</exception>
    public static RouteEndpoint Create(string pluginId, FurionPluginEndpoint declaration, Assembly? assembly,
        IServiceProvider services, string? installPath = null,
        FurionPluginMountSlot mount = FurionPluginMountSlot.Plugin, string routePrefix = FurionDefaults.RoutePrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(services);
        RoutePattern pattern;
        try
        {
            pattern = RoutePatternFactory.Parse(BuildPattern(pluginId, declaration.Path, mount, routePrefix));
        }
        catch (RoutePatternException ex)
        {
            throw new FurionPluginEndpointException($"Endpoint path '{declaration.Path}' is not a valid route pattern.",
                ex);
        }

        var builder = new RouteEndpointBuilder(null!, pattern, 0) { ApplicationServices = services };
        builder.Metadata.Add(new FurionDeclaredEndpointMetadata());
        builder.Metadata.Add(new HttpMethodMetadata([declaration.Method]));
        var permission = string.IsNullOrWhiteSpace(declaration.Permission)
            ? null
            : FurionPluginCodeQualifier.Qualify(pluginId, declaration.Permission);
        builder.Metadata.Add(new FurionPluginEndpointMetadata(pluginId, permission, declaration.Anonymous == true,
            declaration.InteropOnly, declaration.InteropCallers.Count > 0 ? declaration.InteropCallers : null, mount,
            routePrefix));
        if (declaration.Realms.Count > 0)
        {
            builder.Metadata.Add(new FurionRealmAttribute([.. declaration.Realms]));
        }
        if (declaration.Anonymous == true)
        {
            builder.Metadata.Add(new AllowAnonymousAttribute());
        }
        else
        {
            builder.Metadata.Add(new AuthorizeAttribute { Policy = FurionDefaults.FurionPolicyName });
        }

        if (!string.IsNullOrWhiteSpace(declaration.Description))
        {
            builder.Metadata.Add(new EndpointDescriptionAttribute(declaration.Description));
        }

        if (declaration.Tags.Count > 0)
        {
            builder.Metadata.Add(new TagsAttribute(declaration.Tags.ToArray()));
        }

        if (declaration.Integrity is not null)
        {
            builder.Metadata.Add(new FurionRequestSignatureMetadata());
        }

        if (declaration.Handler is not null)
        {
            ArgumentNullException.ThrowIfNull(assembly);
            builder.FilterFactories.Add((_, next) => FurionPluginResultFilter.Wrap(next));
            var (typeName, memberName) = ParseHandler(declaration.Handler);
            var type = ResolveType(assembly, typeName);
            var method = ResolveMethod(type, memberName);
            builder.Metadata.Add(method);
            var routeParameterNames = pattern.Parameters.Select(static parameter => parameter.Name).ToArray();
            RequestDelegateFactory.Create(method, null,
                new RequestDelegateFactoryOptions
                {
                    ServiceProvider = services,
                    RouteParameterNames = routeParameterNames,
                    EndpointBuilder = builder,
                    ThrowOnBadRequest = false
                });
        }
        else if (declaration.File is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
            builder.RequestDelegate = CreateFileDelegate(installPath, declaration.File);
        }
        else
        {
            builder.RequestDelegate = CreateTextDelegate(declaration);
        }

        return (RouteEndpoint)builder.Build();
    }

    /// <summary>
    /// 按挂载槽位拼接完整路由模板
    /// </summary>
    /// <remarks>
    /// 根前端槽无插件标识段。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="path">声明的路由路径</param>
    /// <param name="mount">端点挂载槽位</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>完整路由模板</returns>
    /// <exception cref="FurionPluginRoutePrefixException">声明的路径已经带有挂载前缀时抛出</exception>
    private static string BuildPattern(string pluginId, string path, FurionPluginMountSlot mount, string routePrefix)
    {
        var trimmed = path.TrimStart('/');
        var prefixBody = mount.GetPrefixBody(pluginId, routePrefix);
        if (!string.IsNullOrEmpty(prefixBody)
            && (trimmed.Equals(prefixBody, StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith(prefixBody + "/", StringComparison.OrdinalIgnoreCase)))
        {
            throw new FurionPluginRoutePrefixException(
                $"Endpoint path '{path}' already carries the mount prefix '/{prefixBody}'.");
        }

        return string.IsNullOrEmpty(prefixBody) ? "/" + trimmed : "/" + prefixBody + "/" + trimmed;
    }

    /// <summary>
    /// 创建静态文件回写委托
    /// </summary>
    /// <remarks>
    /// 内容类型按扩展名推断，推断不出按二进制流，文件缺失返回 404。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="file">包内文件路径</param>
    /// <returns>请求委托</returns>
    /// <exception cref="FurionPluginEndpointException">文件路径越出安装目录时抛出</exception>
    private static RequestDelegate CreateFileDelegate(string installPath, string file)
    {
        var root = Path.GetFullPath(installPath);
        var fullPath = Path.GetFullPath(Path.Combine(root,
            file.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
        if (!FurionPluginPaths.IsWithin(root, fullPath))
        {
            throw new FurionPluginEndpointException("Static content file '" + file +
                                                    "' escapes the plugin install directory.");
        }

        var contentType = FurionFrontendContentTypes.Resolve(fullPath);
        return async httpContext =>
        {
            if (!File.Exists(fullPath))
            {
                await FurionProblemResponse.WriteAsync(httpContext, StatusCodes.Status404NotFound,
                    FurionDefaults.PluginStaticContentNotFoundCode, "Not Found", "Static content not found.");
                return;
            }

            FurionFrontendSecurityHeaders.Apply(httpContext.Response);
            httpContext.Response.ContentType = contentType;
            await httpContext.Response.SendFileAsync(fullPath, httpContext.RequestAborted);
        };
    }

    /// <summary>
    /// 创建内联文本回写委托
    /// </summary>
    /// <remarks>
    /// 按声明的内容类型写回，声明为空时回退 text/plain。
    /// </remarks>
    /// <param name="declaration">端点声明</param>
    /// <returns>请求委托</returns>
    private static RequestDelegate CreateTextDelegate(FurionPluginEndpoint declaration)
    {
        var contentType = string.IsNullOrEmpty(declaration.ContentType) ? "text/plain" : declaration.ContentType;
        return async httpContext =>
        {
            httpContext.Response.ContentType = contentType;
            await httpContext.Response.WriteAsync(declaration.Text!, httpContext.RequestAborted);
        };
    }

    /// <summary>
    /// 解析处理器声明
    /// </summary>
    /// <remarks>
    /// 处理器名写成类型名与成员名，中间用冒号。
    /// </remarks>
    /// <param name="handler">处理器声明</param>
    /// <returns>类型名与成员名</returns>
    /// <exception cref="FurionPluginEndpointException">声明格式非法时抛出</exception>
    private static (string TypeName, string MemberName) ParseHandler(string handler)
    {
        var separator = handler.IndexOf(':');
        if (separator < 0)
        {
            throw new FurionPluginEndpointException(
                "Endpoint handler " + handler + " is invalid. Expected Type:Member.");
        }

        var typeName = handler[..separator];
        var memberName = handler[(separator + 1)..];
        if (typeName.Length == 0 || memberName.Length == 0)
        {
            throw new FurionPluginEndpointException(
                "Endpoint handler " + handler + " is invalid. Expected Type:Member.");
        }

        return (typeName, memberName);
    }

    /// <summary>
    /// 解析处理器类型
    /// </summary>
    /// <param name="assembly">插件程序集</param>
    /// <param name="typeName">类型全名或简单名</param>
    /// <returns>类型</returns>
    /// <exception cref="FurionPluginEndpointException">类型不存在或简单名歧义时抛出</exception>
    private static Type ResolveType(Assembly assembly, string typeName)
    {
        var type = assembly.GetType(typeName, throwOnError: false);
        if (type is not null)
        {
            return type;
        }

        var matches = assembly.GetExportedTypes().Where(t => t.Name == typeName).ToArray();
        if (matches.Length == 1)
        {
            return matches[0];
        }

        throw new FurionPluginEndpointException(matches.Length == 0
            ? "Type " + typeName + " is not exported by the plugin assembly."
            : "Type name " + typeName + " is ambiguous; use the full type name.");
    }

    /// <summary>
    /// 解析处理器静态方法
    /// </summary>
    /// <param name="type">处理器类型</param>
    /// <param name="memberName">成员名</param>
    /// <returns>静态方法</returns>
    /// <exception cref="FurionPluginEndpointException">方法不存在、重载歧义或为泛型方法时抛出</exception>
    private static MethodInfo ResolveMethod(Type type, string memberName)
    {
        try
        {
            var method = type.GetMethod(memberName, BindingFlags.Public | BindingFlags.Static) ??
                         throw new FurionPluginEndpointException("Static method " + memberName +
                                                                 " is not exported by type " + type.FullName + ".");
            return method.IsGenericMethodDefinition
                ? throw new FurionPluginEndpointException("Endpoint handler " + memberName +
                                                          " must not be a generic method.")
                : method;
        }
        catch (AmbiguousMatchException ex)
        {
            throw new FurionPluginEndpointException(
                "Static method " + memberName +
                " has multiple overloads; endpoint handlers require a single unambiguous signature.", ex);
        }
    }
}
