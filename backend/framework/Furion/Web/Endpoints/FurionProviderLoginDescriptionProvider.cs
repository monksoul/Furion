// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Furion.Web.Endpoints;

/// <summary>
/// 按认证方式补登录端点的接口描述
/// </summary>
/// <remarks>
/// 每个已激活认证方式生成一条登录接口描述。
/// 有已激活认证方式时去掉带 {provider} 的后备描述，一个都没有时保留。
/// </remarks>
/// <param name="registry">已激活认证方式的登记表</param>
/// <param name="modelMetadataProvider">模型元数据提供器，文档生成器从中读取请求体结构</param>
/// <param name="options">大脑配置</param>
internal sealed class FurionProviderLoginDescriptionProvider(FurionProviderLoginRegistry registry, IModelMetadataProvider modelMetadataProvider, FurionOptions options) : IApiDescriptionProvider
{
    /// <summary>
    /// 后备登录端点的相对路径模板
    /// </summary>
    private string FallbackPath => FurionDefaults.AuthenticationPath(_routePrefix, "/{provider}/login");

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix = options.RoutePrefix;

    /// <inheritdoc />
    public int Order => 2000;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void OnProvidersExecuting(ApiDescriptionProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var fallback = context.Results.FirstOrDefault(description =>
            string.Equals(description.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Normalize(description), FallbackPath, StringComparison.OrdinalIgnoreCase));
        if (fallback is null)
        {
            return;
        }

        var providers = registry.Snapshot();
        if (providers.Count == 0)
        {
            return;
        }

        context.Results.Remove(fallback);
        foreach (var provider in providers)
        {
            context.Results.Add(Create(fallback, provider.PluginId, provider.LoginRequestType));
        }
    }

    /// <inheritdoc />
    public void OnProvidersExecuted(ApiDescriptionProviderContext context)
    {
    }

    /// <summary>
    /// 按后备描述复制认证方式的登录描述
    /// </summary>
    /// <param name="fallback">后备登录端点的接口描述</param>
    /// <param name="providerId">认证方式插件标识</param>
    /// <param name="loginRequestType">认证方式声明的登录请求体类型，空表示任意 JSON</param>
    /// <returns>认证方式的登录接口描述</returns>
    private ApiDescription Create(ApiDescription fallback, string providerId, Type? loginRequestType)
    {
        var requestType = loginRequestType ?? typeof(JsonElement);
        var description = new ApiDescription
        {
            HttpMethod = "POST",
            RelativePath = FurionDefaults.AuthenticationPath(_routePrefix, "/" + providerId + "/login").TrimStart('/'),
            GroupName = fallback.GroupName,
            ActionDescriptor = fallback.ActionDescriptor,
        };

        description.SupportedRequestFormats.Add(new ApiRequestFormat { MediaType = "application/json" });
        description.ParameterDescriptions.Add(new ApiParameterDescription
        {
            Name = requestType.Name,
            Type = requestType,
            Source = BindingSource.Body,
            IsRequired = true,
            ModelMetadata = modelMetadataProvider.GetMetadataForType(requestType),
        });
        description.SupportedResponseTypes.Add(new ApiResponseType
        {
            StatusCode = StatusCodes.Status200OK,
            Type = typeof(FurionLoginResponse),
        });

        return description;
    }

    /// <summary>
    /// 规范化接口相对路径为带前导斜杠的形式
    /// </summary>
    /// <param name="description">接口描述</param>
    /// <returns>带前导斜杠的相对路径</returns>
    private static string Normalize(ApiDescription description)
        => "/" + (description.RelativePath ?? string.Empty).TrimStart('/');
}
