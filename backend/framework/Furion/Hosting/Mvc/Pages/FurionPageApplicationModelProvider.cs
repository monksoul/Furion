// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Furion.Hosting.Mvc.Pages;

/// <summary>
/// 插件 Razor 页面归属信息提供器
/// </summary>
/// <remarks>
/// 授权规则与控制器一致，无标注不注入授权要求。
/// <see cref="AllowAnonymousAttribute" /> 显式放行，<see cref="FurionPermissionAttribute" /> 走 Furion 策略。
/// 处理器上的授权特性对整页生效。
/// </remarks>
internal sealed class FurionPageApplicationModelProvider : IPageApplicationModelProvider
{
    /// <summary>
    /// 提供器次序
    /// </summary>
    /// <remarks>
    /// 排在原生页面应用模型提供器之后。
    /// </remarks>
    private const int ProviderOrder = -950;

    /// <summary>
    /// 插件归属解析
    /// </summary>
    private readonly IFurionControllerPluginProvider _pluginProvider;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 初始化插件页面应用模型提供器
    /// </summary>
    /// <param name="pluginProvider">插件归属解析</param>
    /// <param name="brainOptions">大脑配置，空时使用默认路由前缀</param>
    /// <exception cref="ArgumentNullException">插件归属解析为空时抛出</exception>
    public FurionPageApplicationModelProvider(IFurionControllerPluginProvider pluginProvider, FurionOptions? brainOptions = null)
    {
        ArgumentNullException.ThrowIfNull(pluginProvider);
        _pluginProvider = pluginProvider;
        _routePrefix = brainOptions?.RoutePrefix ?? FurionDefaults.RoutePrefix;
    }

    /// <inheritdoc />
    public int Order => ProviderOrder;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    /// <exception cref="InvalidOperationException">处理器混用允许匿名与需要授权时抛出</exception>
    /// <exception cref="InvalidOperationException">处理器权限声明不一致时抛出</exception>
    public void OnProvidersExecuting(PageApplicationModelProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var pageModel = context.PageApplicationModel;
        if (pageModel is null)
        {
            return;
        }

        var assembly = pageModel.PageType?.Assembly ?? context.PageType?.Assembly;
        if (assembly is null || !_pluginProvider.TryGetPluginId(assembly, out var pluginId) || string.IsNullOrWhiteSpace(pluginId))
        {
            return;
        }

        var mount = _pluginProvider.TryGetPluginMount(assembly, out var resolvedMount) ? resolvedMount : FurionPluginMountSlot.Plugin;
        _pluginProvider.TryGetPluginRoutePrefix(assembly, out var routePrefix);
        var prefixBody = mount.GetPrefixBody(pluginId!, routePrefix);

        var attributes = pageModel.HandlerTypeAttributes;
        var handlerAttributeSets = pageModel.HandlerMethods.Select(static handler => handler.Attributes.ToArray()).ToArray();
        var handlerAttributes = handlerAttributeSets.SelectMany(static attributes => attributes).ToArray();
        FurionAuthorizeMetadata.BindBareAuthorize(attributes);
        FurionAuthorizeMetadata.BindBareAuthorize(handlerAttributes);
        FurionAuthorizeMetadata.BindBareAuthorize(pageModel.EndpointMetadata);

        var pageAnonymous = attributes.OfType<IAllowAnonymous>().Any();
        var handlerAnonymous = handlerAttributeSets.Select(static handlerAttributes => handlerAttributes.OfType<IAllowAnonymous>().Any()).ToArray();
        var anonymous = pageAnonymous || (handlerAnonymous.Length > 0 && handlerAnonymous.All(static value => value));
        if (!pageAnonymous && handlerAnonymous.Any(static value => value) && !handlerAnonymous.All(static value => value))
        {
            throw new InvalidOperationException(
                $"Page '{pageModel.PageType?.FullName}' mixes [AllowAnonymous] handlers with protected handlers. Razor Pages authorizes the whole page, so move [AllowAnonymous] to the page model.");
        }

        var pagePermission = ResolvePermission(attributes, pluginId!);
        var handlerPermissions = handlerAttributeSets
            .Select(handlerAttributeSet => ResolvePermission(handlerAttributeSet, pluginId!))
            .ToArray();
        var declaredHandlerPermissions = handlerPermissions.Where(static permission => permission is { Length: > 0 }).ToArray();
        var permission = pagePermission;
        if (declaredHandlerPermissions.Length > 0)
        {
            var uniformHandlerPermission = handlerPermissions.Length == declaredHandlerPermissions.Length
                && declaredHandlerPermissions.Distinct(StringComparer.Ordinal).Count() == 1;
            if (string.IsNullOrEmpty(pagePermission) && uniformHandlerPermission)
            {
                permission = declaredHandlerPermissions[0];
            }
            else if (!uniformHandlerPermission
                     || !string.Equals(declaredHandlerPermissions[0], pagePermission, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Page '{pageModel.PageType?.FullName}' declares [FurionPermission] on handlers. Razor Pages authorizes the whole page, so move the attribute to the page model.");
            }
        }

        if (!anonymous)
        {
            AddPermissionPolicy(pageModel.EndpointMetadata, permission is { Length: > 0 });
        }
        if (!anonymous && handlerAttributes.OfType<IAuthorizeData>().Any())
        {
            foreach (var auth in handlerAttributes.OfType<AuthorizeAttribute>())
            {
                if (string.IsNullOrEmpty(auth.Policy)
                    && string.IsNullOrEmpty(auth.Roles)
                    && string.IsNullOrEmpty(auth.AuthenticationSchemes))
                {
                    auth.Policy = FurionDefaults.FurionPolicyName;
                }
            }

            if (!pageModel.EndpointMetadata.OfType<IAuthorizeData>().Any())
            {
                pageModel.EndpointMetadata.Add(handlerAttributes.OfType<IAuthorizeData>().First());
            }
        }
        if (!pageModel.EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Any())
        {
            pageModel.EndpointMetadata.Add(new FurionPluginEndpointMetadata(pluginId!, permission, Anonymous: anonymous, Mount: mount, RoutePrefix: _routePrefix, PrefixBody: prefixBody));
        }
    }

    /// <inheritdoc />
    public void OnProvidersExecuted(PageApplicationModelProviderContext context)
    {
    }

    /// <summary>
    /// 声明权限时补 Furion 授权策略
    /// </summary>
    /// <remarks>
    /// 已有 Furion 策略时不重复添加。
    /// </remarks>
    /// <param name="endpointMetadata">页面端点元数据</param>
    /// <param name="requiresPermission">页面是否声明了权限</param>
    private static void AddPermissionPolicy(IList<object> endpointMetadata, bool requiresPermission)
    {
        if (requiresPermission
            && endpointMetadata.OfType<AuthorizeAttribute>().Any(static auth => string.Equals(auth.Policy, FurionDefaults.FurionPolicyName, StringComparison.Ordinal)) is false)
        {
            endpointMetadata.Add(new AuthorizeAttribute { Policy = FurionDefaults.FurionPolicyName });
        }
    }

    /// <summary>
    /// 按页面权限声明派生完整权限标识
    /// </summary>
    /// <param name="attributes">页面类型特性</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>所需完整权限标识，无声明时为空</returns>
    private static string? ResolvePermission(IReadOnlyList<object> attributes, string pluginId)
    {
        var permission = attributes.OfType<FurionPermissionAttribute>().FirstOrDefault()?.Permission;
        return string.IsNullOrWhiteSpace(permission) ? null : FurionPluginCodeQualifier.Qualify(pluginId, permission);
    }
}
