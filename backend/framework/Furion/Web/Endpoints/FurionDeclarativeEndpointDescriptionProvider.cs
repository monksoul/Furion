// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

namespace Furion.Web.Endpoints;

/// <summary>
/// 为没有处理器方法的端点补接口描述
/// </summary>
/// <remarks>
/// 覆盖插件清单里声明、没有处理器方法的端点。
/// </remarks>
/// <param name="endpoints">插件端点数据源</param>
/// <param name="modelMetadataProvider">模型元数据提供器</param>
internal sealed class FurionDeclarativeEndpointDescriptionProvider(
    FurionPluginEndpointDataSource endpoints,
    IModelMetadataProvider modelMetadataProvider) : IApiDescriptionProvider
{
    /// <inheritdoc />
    public int Order => 0;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void OnProvidersExecuting(ApiDescriptionProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (var endpoint in endpoints.Endpoints)
        {
            if (endpoint is not RouteEndpoint route
                || route.Metadata.GetMetadata<MethodInfo>() is not null
                || route.Metadata.GetMetadata<IHttpMethodMetadata>() is not { } methods
                || route.RoutePattern.RawText is not { Length: > 0 } template)
            {
                continue;
            }

            if (route.Metadata.GetMetadata<FurionDeclaredEndpointMetadata>() is null)
            {
                continue;
            }

            var plugin = route.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
            foreach (var method in methods.HttpMethods)
            {
                context.Results.Add(Create(route, plugin, template, method));
            }
        }
    }

    /// <inheritdoc />
    public void OnProvidersExecuted(ApiDescriptionProviderContext context)
    {
    }

    /// <summary>
    /// 创建单条接口描述
    /// </summary>
    /// <param name="route">路由端点</param>
    /// <param name="plugin">插件归属元数据</param>
    /// <param name="template">路由模板</param>
    /// <param name="method">HTTP 谓词</param>
    /// <returns>接口描述</returns>
    private ApiDescription Create(RouteEndpoint route, FurionPluginEndpointMetadata? plugin, string template,
        string method)
    {
        var metadata = new List<object>();
        if (plugin is not null)
        {
            metadata.Add(plugin);
        }

        metadata.AddRange(route.Metadata);
        var action = new ActionDescriptor
        {
            DisplayName = route.DisplayName ?? template,
            EndpointMetadata = metadata,
            RouteValues = { ["controller"] = plugin?.PluginId ?? FirstSegment(template) },
        };

        var description = new ApiDescription
        {
            HttpMethod = method,
            RelativePath = template.TrimStart('/'),
            ActionDescriptor = action,
        };

        AddParameters(route, description);

        AddResponses(route, description);
        return description;
    }

    /// <summary>
    /// 取路由模板首段
    /// </summary>
    /// <param name="template">路由模板</param>
    /// <returns>首段</returns>
    private static string FirstSegment(string template)
    {
        var trimmed = template.TrimStart('/');
        var separator = trimmed.IndexOf('/');
        return separator < 0 ? trimmed : trimmed[..separator];
    }

    /// <summary>
    /// 补齐接口参数
    /// </summary>
    /// <remarks>
    /// 只补路径参数与请求体参数，不补查询参数。
    /// </remarks>
    /// <param name="route">路由端点</param>
    /// <param name="description">接口描述</param>
    private void AddParameters(RouteEndpoint route, ApiDescription description)
    {
        foreach (var parameter in route.RoutePattern.Parameters)
        {
            description.ParameterDescriptions.Add(new ApiParameterDescription
            {
                Name = parameter.Name,
                Type = typeof(string),
                Source = BindingSource.Path,
                IsRequired = !parameter.IsOptional,
            });
        }

        if (route.Metadata.GetMetadata<IAcceptsMetadata>() is not { } accepts)
        {
            return;
        }

        var requestType = accepts.RequestType ?? typeof(void);
        description.ParameterDescriptions.Add(new ApiParameterDescription
        {
            Name = requestType.Name,
            Type = requestType,
            Source = BindingSource.Body,
            IsRequired = !accepts.IsOptional,
            ModelMetadata = modelMetadataProvider.GetMetadataForType(requestType),
        });

        foreach (var contentType in accepts.ContentTypes)
        {
            description.SupportedRequestFormats.Add(new ApiRequestFormat { MediaType = contentType });
        }
    }

    /// <summary>
    /// 补齐接口响应
    /// </summary>
    /// <remarks>
    /// 端点声明了响应类型时按声明补齐，否则按文本响应处理。
    /// </remarks>
    /// <param name="route">路由端点</param>
    /// <param name="description">接口描述</param>
    private static void AddResponses(RouteEndpoint route, ApiDescription description)
    {
        var produces = route.Metadata.OfType<IProducesResponseTypeMetadata>().ToArray();
        if (produces.Length == 0)
        {
            description.SupportedResponseTypes.Add(new ApiResponseType
            {
                StatusCode = StatusCodes.Status200OK,
                Type = typeof(string)
            });
            return;
        }

        foreach (var item in produces)
        {
            var responseType = new ApiResponseType { StatusCode = item.StatusCode, Type = item.Type };
            foreach (var contentType in item.ContentTypes)
            {
                responseType.ApiResponseFormats.Add(new ApiResponseFormat { MediaType = contentType });
            }

            description.SupportedResponseTypes.Add(responseType);
        }
    }
}
