// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 为插件控制器补齐路由与授权语义的约定
/// </summary>
/// <remarks>
/// 路由段由类名剥离尾缀生成，同程序集两个控制器落到同一模板时报错。
/// 控制器地址按插件挂载槽位收编到插件公开前缀下，根槽直接挂宿主根。
/// 管理槽挂在统一管理前缀，不带插件标识。
/// </remarks>
internal sealed class FurionControllerConvention : IApplicationModelProvider, IApplicationModelConvention
{
    /// <summary>
    /// 应用模型提供器次序
    /// </summary>
    private const int ProviderOrder = -950;

    /// <summary>
    /// 控制器约定选项
    /// </summary>
    private readonly FurionControllerOptions _options;

    /// <summary>
    /// 控制器归属插件标识与挂载槽位解析
    /// </summary>
    private readonly IFurionControllerPluginProvider _pluginProvider;

    /// <summary>
    /// 插件动态端点数据源
    /// </summary>
    private readonly FurionPluginEndpointDataSource? _endpointSource;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionControllerConvention> _logger;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 宿主授权策略提供器，空时不校验策略可达性
    /// </summary>
    private readonly IAuthorizationPolicyProvider? _authorizationPolicyProvider;

    /// <summary>
    /// 待校验的插件控制器授权策略引用收集器
    /// </summary>
    private readonly FurionControllerAuthorizationPolicyCollector _authorizationPolicyChecks;

    /// <summary>
    /// 插件单次调用限时的上限
    /// </summary>
    private readonly TimeSpan _maxInvocationTimeout;

    /// <summary>
    /// 初始化插件控制器约定
    /// </summary>
    /// <param name="options">控制器约定选项</param>
    /// <param name="pluginProvider">插件归属与挂载槽位解析，空时按装载上下文解析</param>
    /// <param name="endpointSource">插件动态端点数据源，空时不与最小 API 端点跨查重</param>
    /// <param name="logger">日志记录器，空时不记日志</param>
    /// <param name="brainOptions">大脑配置，空时使用默认路由前缀</param>
    /// <param name="authorizationPolicyProvider">宿主授权策略提供器，空时不校验策略可达性</param>
    /// <param name="authorizationPolicyChecks">授权策略引用收集器，空时新建</param>
    /// <exception cref="ArgumentNullException">配置选项为空时抛出</exception>
    public FurionControllerConvention(IOptions<FurionControllerOptions> options,
        IFurionControllerPluginProvider? pluginProvider = null, FurionPluginEndpointDataSource? endpointSource = null,
        ILogger<FurionControllerConvention>? logger = null, FurionOptions? brainOptions = null,
        IAuthorizationPolicyProvider? authorizationPolicyProvider = null,
        FurionControllerAuthorizationPolicyCollector? authorizationPolicyChecks = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _pluginProvider = pluginProvider ?? new FurionLoadContextControllerPluginProvider();
        _endpointSource = endpointSource;
        _logger = logger ?? NullLogger<FurionControllerConvention>.Instance;
        _routePrefix = brainOptions?.RoutePrefix ?? FurionDefaults.RoutePrefix;
        _requirePluginAuthorization = brainOptions?.Security.RequirePluginAuthorization ?? false;
        _authorizationPolicyProvider = authorizationPolicyProvider;
        _authorizationPolicyChecks = authorizationPolicyChecks ?? new FurionControllerAuthorizationPolicyCollector();
        _maxInvocationTimeout = FurionPluginInvocationTimeouts.Scale(
            brainOptions?.PluginCall.InvocationTimeout ?? FurionDefaults.PluginInvocationTimeout,
            FurionPluginInvocationTimeouts.Multiplier);
    }

    /// <summary>
    /// 是否给未标注授权的插件控制器动作补登录要求
    /// </summary>
    private readonly bool _requirePluginAuthorization;

    /// <inheritdoc />
    public int Order => ProviderOrder;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    /// <exception cref="FurionControllerRouteException">同程序集内两个控制器落到同一路由模板时抛出</exception>
    /// <exception cref="FurionPluginRoutePrefixException">路由模板已手写插件公开前缀时抛出</exception>
    /// <exception cref="FurionPluginEndpointTimeoutException">插件控制器声明的调用限时非正或超过上限时抛出</exception>
    public void OnProvidersExecuting(ApplicationModelProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var segments = new Dictionary<Assembly, Dictionary<string, Type>>();
        foreach (var controller in context.Result.Controllers)
        {
            var marker = GetMarker(controller);
            var isPlugin = _pluginProvider.TryGetPluginId(controller.ControllerType.Assembly, out var pluginId)
                           && !string.IsNullOrWhiteSpace(pluginId);

            if (marker is null && !isPlugin)
            {
                continue;
            }

            EnsureApiExplorerVisibility(controller);

            if (marker is not null)
            {
                InjectApiControllerAttribute(controller);
                InjectControllerRoute(controller, marker, segments);
            }

            if (isPlugin)
            {
                EnforcePluginRoutePrefix(controller, pluginId!);
                ValidateInvocationMetadata(controller);
                if (marker is null)
                {
                    InjectPluginVerbConstraints(controller);
                }
            }
        }
    }

    /// <inheritdoc />
    public void OnProvidersExecuted(ApplicationModelProviderContext context)
    {
    }

    /// <summary>
    /// 校验插件控制器声明的调用限时
    /// </summary>
    /// <remarks>
    /// 控制器与动作各最多声明一处。
    /// </remarks>
    /// <param name="controller">插件控制器模型</param>
    /// <exception cref="FurionPluginEndpointTimeoutException">限时非正或超过上限时抛出</exception>
    private void ValidateInvocationMetadata(ControllerModel controller)
    {
        FurionPluginInvocationMetadataValidator.Validate(
            controller.Attributes.OfType<FurionPluginInvocationMetadataAttribute>().FirstOrDefault(),
            _maxInvocationTimeout);
        foreach (var action in controller.Actions)
        {
            FurionPluginInvocationMetadataValidator.Validate(
                action.Attributes.OfType<FurionPluginInvocationMetadataAttribute>().FirstOrDefault(),
                _maxInvocationTimeout);
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">应用模型为空时抛出</exception>
    /// <exception cref="FurionPluginRouteMappingException">根槽动作路由与已登记端点冲突时抛出</exception>
    public void Apply(ApplicationModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var seenRootRoutes = new List<(string? Method, string Pattern)>();
        foreach (var controller in model.Controllers)
        {
            var marker = GetMarker(controller);
            if (marker is not null)
            {
                if (!string.IsNullOrWhiteSpace(marker.Name))
                {
                    controller.ControllerName = marker.Name;
                }

                foreach (var action in controller.Actions)
                {
                    ApplyActionDefaults(action);
                }
            }

            if (_pluginProvider.TryGetPluginMount(controller.ControllerType.Assembly, out var mount)
                && mount == FurionPluginMountSlot.Root
                && _pluginProvider.TryGetPluginId(controller.ControllerType.Assembly, out var pluginId)
                && !string.IsNullOrWhiteSpace(pluginId))
            {
                EnsureRootRoutesUnique(controller, pluginId, seenRootRoutes);
            }
        }

        WarnActionsWithoutVerbConstraint(model);
    }

    /// <summary>
    /// 对无谓词约束的动作记启动期警告
    /// </summary>
    /// <remarks>
    /// 无方法约束的动作按原生语义匹配任意谓词，OpenAPI 生成器会拒绝这类动作。
    /// 只记录警告，不注入谓词，匹配语义不变。
    /// </remarks>
    /// <param name="model">应用模型</param>
    private void WarnActionsWithoutVerbConstraint(ApplicationModel model)
    {
        foreach (var controller in model.Controllers)
        {
            var marker = GetMarker(controller);
            var isPlugin = _pluginProvider.TryGetPluginId(controller.ControllerType.Assembly, out var pluginId)
                           && !string.IsNullOrWhiteSpace(pluginId);

            if (marker is null && !isPlugin)
            {
                continue;
            }

            foreach (var action in controller.Actions)
            {
                if (action.Selectors.Count == 0
                    || action.Selectors.Any(static selector =>
                        selector.ActionConstraints.OfType<HttpMethodActionConstraint>().Any()))
                {
                    continue;
                }

                var controllerName = string.IsNullOrWhiteSpace(controller.ControllerName)
                    ? controller.ControllerType.Name
                    : controller.ControllerName;
                _logger.LogWarning(
                    "Controller action {Controller}.{Action} has no HTTP method constraint and matches any verb; OpenAPI generators reject actions without an explicit verb attribute.",
                    controllerName,
                    action.ActionName);
            }
        }
    }

    /// <summary>
    /// 读取标记特性
    /// </summary>
    /// <remarks>
    /// 继承的标记也生效。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <returns>标记特性，未标记时为空</returns>
    private static FurionControllerAttribute? GetMarker(ControllerModel controller) =>
        controller.Attributes.OfType<FurionControllerAttribute>().FirstOrDefault();

    /// <summary>
    /// 补齐插件动作的谓词约束
    /// </summary>
    /// <remarks>
    /// 动作没有显式路由与谓词时按方法名前缀补谓词。
    /// 方法名未命中前缀且默认谓词为空时不注入，动作匹配任意谓词。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    private void InjectPluginVerbConstraints(ControllerModel controller)
    {
        foreach (var action in controller.Actions)
        {
            if (action.Selectors.Count == 0 || HasExplicitRoute(action.Attributes) ||
                HasExplicitVerb(action.Attributes))
            {
                continue;
            }

            if (action.Selectors.Any(static selector =>
                    selector.ActionConstraints.OfType<HttpMethodActionConstraint>().Any()))
            {
                continue;
            }

            if (ResolveVerb(action.ActionName) is not { } verb)
            {
                continue;
            }

            action.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint([verb]));
        }
    }

    /// <summary>
    /// 补齐接口文档可见性
    /// </summary>
    /// <remarks>
    /// 显式设置过的一律保留，未设置时按可见处理。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    private static void EnsureApiExplorerVisibility(ControllerModel controller)
    {
        controller.ApiExplorer.IsVisible ??= true;
        foreach (var action in controller.Actions)
        {
            action.ApiExplorer.IsVisible ??= true;
        }
    }

    /// <summary>
    /// 注入 <see cref="ApiControllerAttribute" /> 特性
    /// </summary>
    /// <remarks>
    /// 已有 <see cref="ApiControllerAttribute" /> 时不重复添加。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    private static void InjectApiControllerAttribute(ControllerModel controller)
    {
        if (controller.Attributes.OfType<ApiControllerAttribute>().Any())
        {
            return;
        }

        ((IList<object>)controller.Attributes).Add(new ApiControllerAttribute());
    }

    /// <summary>
    /// 注入控制器路由
    /// </summary>
    /// <remarks>
    /// 同程序集生成相同路由段时报错。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="marker">标记特性</param>
    /// <param name="segments">按程序集登记的路由段表</param>
    private void InjectControllerRoute(ControllerModel controller, FurionControllerAttribute marker,
        Dictionary<Assembly, Dictionary<string, Type>> segments)
    {
        if (controller.Selectors.Any(static selector => !string.IsNullOrEmpty(selector.AttributeRouteModel?.Template)))
        {
            return;
        }

        var segment = ResolveRouteSegment(controller, marker);
        var template = _options.ControllerRouteTemplate.Replace("[controller]", segment, StringComparison.Ordinal);
        controller.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(template));
        RegisterRouteSegment(segments, controller, template);
    }

    /// <summary>
    /// 把插件控制器路由收编到插件公开前缀下
    /// </summary>
    /// <remarks>
    /// 类级无路由时补约定模板，动作无需路由特性即可暴露。
    /// 绝对动作模板挂到公开前缀根下，相对模板与类级模板组合。
    /// 路由名按插件收编成插件内唯一，两个插件同名不冲突。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="FurionPluginRoutePrefixException">路由模板已手写插件公开前缀时抛出</exception>
    private void EnforcePluginRoutePrefix(ControllerModel controller, string pluginId)
    {
        _pluginProvider.TryGetPluginMount(controller.ControllerType.Assembly, out var mount);
        if (mount == FurionPluginMountSlot.Root)
        {
            EnforceRootController(controller, pluginId);
            return;
        }

        _pluginProvider.TryGetPluginRoutePrefix(controller.ControllerType.Assembly, out var routePrefix);
        var prefixBody = mount.GetPrefixBody(pluginId, routePrefix);

        var controllerHasExplicitRoute =
            controller.Selectors.Any(static selector => selector.AttributeRouteModel?.Template is { Length: > 0 });

        if (!controllerHasExplicitRoute)
        {
            var template = _options.ControllerRouteTemplate + "/" + _options.ActionRouteTemplate + "/{id?}";
            controller.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(template));
        }

        foreach (var selector in controller.Selectors)
        {
            if (selector.AttributeRouteModel?.Template is { Length: > 0 })
            {
                Prefixize(selector.AttributeRouteModel!, prefixBody);
            }
        }

        foreach (var action in controller.Actions)
        {
            var actionAnonymous = ResolveAnonymous(controller, action);
            var permission = ResolvePermission(controller, action, pluginId);
            foreach (var selector in action.Selectors)
            {
                QualifyRouteName(selector.AttributeRouteModel, pluginId);
                if (selector.AttributeRouteModel?.Template is { Length: > 0 } template)
                {
                    var (absolute, body) = SplitAbsolute(template);

                    if (!(controllerHasExplicitRoute && !absolute))
                    {
                        EnsureNotAlreadyPrefixed(body, prefixBody, template);
                        selector.AttributeRouteModel!.Template = "/" + prefixBody + "/" + body.TrimStart('/');
                    }
                }

                if (selector.EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Any() is false)
                {
                    selector.EndpointMetadata.Add(new FurionPluginEndpointMetadata(pluginId, permission,
                        Anonymous: actionAnonymous, Mount: mount, RoutePrefix: _routePrefix, PrefixBody: prefixBody));
                }

                ApplyRealm(controller, action, selector);
                CollectAuthorizationPolicies(controller, action, selector, pluginId);
                NormalizeAuthorization(controller, action, selector, actionAnonymous, permission is { Length: > 0 }, _requirePluginAuthorization);
            }

            action.RouteValues[FurionDefaults.PluginRouteValueName] = pluginId;
        }
    }

    /// <summary>
    /// 补齐根槽控制器的插件归属与授权
    /// </summary>
    /// <remarks>
    /// 路由模板保持原样，不加插件前缀，端点直接挂宿主根。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="pluginId">归属插件标识</param>
    private void EnforceRootController(ControllerModel controller, string pluginId)
    {
        foreach (var action in controller.Actions)
        {
            var actionAnonymous = ResolveAnonymous(controller, action);
            var permission = ResolvePermission(controller, action, pluginId);
            foreach (var selector in action.Selectors)
            {
                QualifyRouteName(selector.AttributeRouteModel, pluginId);
                if (selector.EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Any() is false)
                {
                    selector.EndpointMetadata.Add(new FurionPluginEndpointMetadata(pluginId, permission,
                        Anonymous: actionAnonymous, Mount: FurionPluginMountSlot.Root, RoutePrefix: _routePrefix));
                }

                ApplyRealm(controller, action, selector);
                CollectAuthorizationPolicies(controller, action, selector, pluginId);
                NormalizeAuthorization(controller, action, selector, actionAnonymous, permission is { Length: > 0 }, _requirePluginAuthorization);
            }

            action.RouteValues[FurionDefaults.PluginRouteValueName] = pluginId;
        }
    }

    /// <summary>
    /// 校验根槽控制器动作路由在宿主根唯一
    /// </summary>
    /// <remarks>
    /// 根槽端点直接挂宿主根，没有插件标识段隔离。
    /// 与其他根槽控制器或最小 API 端点同方法同模板时启动期失败，无谓词的动作按任意谓词计。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="seen">已登记的根槽路由表，方法为空表示匹配任意谓词</param>
    /// <exception cref="FurionPluginRouteMappingException">动作路由与已登记端点冲突时抛出</exception>
    private void EnsureRootRoutesUnique(ControllerModel controller, string pluginId,
        List<(string? Method, string Pattern)> seen)
    {
        var classTemplate = controller.Selectors
            .FirstOrDefault(static selector => !string.IsNullOrEmpty(selector.AttributeRouteModel?.Template))
            ?.AttributeRouteModel?.Template;

        foreach (var action in controller.Actions)
        {
            foreach (var selector in action.Selectors)
            {
                if (selector.AttributeRouteModel?.Template is not { Length: > 0 } actionTemplate)
                {
                    continue;
                }

                var method = ResolveHttpMethod(selector);
                var label = method is null ? "ANY" : method.ToUpperInvariant();
                var pattern = CombineRootTemplate(classTemplate, actionTemplate)
                    .Replace("[controller]", controller.ControllerName, StringComparison.OrdinalIgnoreCase)
                    .Replace("[action]", action.ActionName, StringComparison.OrdinalIgnoreCase);

                if (seen.Any(registration => MethodsOverlap(method, registration.Method) &&
                                             string.Equals(
                                                 FurionRouteTemplateNormalizer.Normalize(registration.Pattern),
                                                 FurionRouteTemplateNormalizer.Normalize(pattern),
                                                 StringComparison.OrdinalIgnoreCase)))
                {
                    throw new FurionPluginRouteMappingException(
                        $"Root-frontend controller '{controller.ControllerType.FullName}' of plugin '{pluginId}' maps '{label} {pattern}', which is already registered by another root-frontend controller.");
                }

                seen.Add((method, pattern));

                if (_endpointSource?.HasEndpoint(method, pattern) == true)
                {
                    throw new FurionPluginRouteMappingException(
                        $"Root-frontend controller '{controller.ControllerType.FullName}' of plugin '{pluginId}' maps '{label} {pattern}', which conflicts with an endpoint already registered at the host root.");
                }
            }
        }
    }

    /// <summary>
    /// 判定两个根槽端点的方法集合是否相交
    /// </summary>
    /// <param name="left">左方法，空表示任意谓词</param>
    /// <param name="right">右方法，空表示任意谓词</param>
    /// <returns>相交返回真</returns>
    private static bool MethodsOverlap(string? left, string? right)
        => left is null || right is null || string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 组合根槽控制器类级与动作路由模板
    /// </summary>
    /// <param name="classTemplate">类级路由模板，空时无类级前缀</param>
    /// <param name="actionTemplate">动作路由模板</param>
    /// <returns>以斜杠起头的完整路由模板，未展开令牌</returns>
    private static string CombineRootTemplate(string? classTemplate, string actionTemplate)
    {
        var (absolute, body) = SplitAbsolute(actionTemplate);
        if (absolute || string.IsNullOrEmpty(classTemplate))
        {
            return "/" + body;
        }

        return "/" + classTemplate.TrimStart('/') + "/" + body;
    }

    /// <summary>
    /// 读取选择器声明的 HTTP 谓词
    /// </summary>
    /// <param name="selector">端点选择器模型</param>
    /// <returns>首个谓词，无谓词约束时为空</returns>
    private static string? ResolveHttpMethod(SelectorModel selector) =>
        selector.ActionConstraints.OfType<HttpMethodActionConstraint>().FirstOrDefault()?.HttpMethods.FirstOrDefault();

    /// <summary>
    /// 按授权特性推导动作是否匿名可访问
    /// </summary>
    /// <param name="controller">控制器模型</param>
    /// <param name="action">动作模型，空时只看控制器级特性</param>
    /// <returns>控制器或动作允许匿名时为真</returns>
    private static bool ResolveAnonymous(ControllerModel controller, ActionModel? action = null)
    {
        return controller.Attributes.OfType<IAllowAnonymous>().Any()
               || action?.Attributes.OfType<IAllowAnonymous>().Any() is true;
    }

    /// <summary>
    /// 收集动作引用的授权策略
    /// </summary>
    /// <remarks>
    /// 插件容器里注册的策略对宿主不可见，运行期请求会变成 500。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="action">动作模型</param>
    /// <param name="selector">端点选择器模型</param>
    /// <param name="pluginId">归属插件标识</param>
    private void CollectAuthorizationPolicies(ControllerModel controller, ActionModel action, SelectorModel selector,
        string pluginId)
    {
        if (_authorizationPolicyProvider is null)
        {
            return;
        }

        var controllerName = string.IsNullOrWhiteSpace(controller.ControllerName)
            ? controller.ControllerType.Name
            : controller.ControllerName;
        foreach (var authorize in selector.EndpointMetadata.OfType<IAuthorizeData>())
        {
            if (string.IsNullOrWhiteSpace(authorize.Policy))
            {
                continue;
            }

            _authorizationPolicyChecks.Record(pluginId, controllerName, action.ActionName, authorize.Policy);
        }
    }

    /// <summary>
    /// 异步校验动作引用的授权策略在宿主侧可达
    /// </summary>
    /// <remarks>
    /// 宿主启动时调用，任一策略不可达即失败。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginOperationException">策略在宿主侧不可达时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌已取消时抛出</exception>
    internal async Task ValidateAuthorizationPoliciesAsync(CancellationToken cancellationToken = default)
    {
        if (_authorizationPolicyProvider is null)
        {
            return;
        }

        foreach (var check in _authorizationPolicyChecks.Snapshot())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await _authorizationPolicyProvider.GetPolicyAsync(check.Policy).ConfigureAwait(false) is null)
            {
                throw FurionPluginOperationException.ControllerAuthorizationPolicyMissing(check.PluginId,
                    check.ControllerName, check.ActionName, check.Policy);
            }
        }
    }

    /// <summary>
    /// 归一动作端点的授权
    /// </summary>
    /// <remarks>
    /// 匿名动作补 <see cref="AllowAnonymousAttribute" />。
    /// 没有授权标注且未声明权限的动作不注入授权要求，登录要求由宿主配置决定。
    /// 开启 <c>Furion:Security:RequirePluginAuthorization</c> 后，未标注授权且未显式匿名的动作补 <c>Furion</c> 策略。
    /// 声明权限的动作补 <c>Furion</c> 策略，空 <see cref="AuthorizeAttribute" /> 补 <c>FurionBearer</c> 认证方案与 <c>Furion</c> 策略。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="action">动作模型</param>
    /// <param name="selector">端点选择器模型</param>
    /// <param name="anonymous">动作是否匿名可访问</param>
    /// <param name="requiresPermission">动作是否声明了权限</param>
    /// <param name="requireAuthorization">是否给未标注授权的动作补登录要求</param>
    private static void NormalizeAuthorization(ControllerModel controller, ActionModel action, SelectorModel selector, bool anonymous, bool requiresPermission, bool requireAuthorization)
    {
        if (anonymous)
        {
            if (selector.EndpointMetadata.OfType<IAllowAnonymous>().Any() is false)
            {
                selector.EndpointMetadata.Add(new AllowAnonymousAttribute());
            }

            return;
        }

        FurionAuthorizeMetadata.BindBareAuthorize(controller.Attributes);
        FurionAuthorizeMetadata.BindBareAuthorize(action.Attributes);
        FurionAuthorizeMetadata.BindBareAuthorize(selector.EndpointMetadata);

        if (selector.EndpointMetadata.OfType<IAuthorizeData>().Any() is false
            && selector.EndpointMetadata.OfType<IAllowAnonymous>().Any() is false)
        {
            if (requiresPermission || requireAuthorization)
            {
                selector.EndpointMetadata.Add(new AuthorizeAttribute { Policy = FurionDefaults.FurionPolicyName });
            }

            return;
        }

        if (requiresPermission
            && selector.EndpointMetadata.OfType<AuthorizeAttribute>().Any(static auth =>
                string.Equals(auth.Policy, FurionDefaults.FurionPolicyName, StringComparison.Ordinal)) is false)
        {
            selector.EndpointMetadata.Add(new AuthorizeAttribute { Policy = FurionDefaults.FurionPolicyName });
        }
    }

    /// <summary>
    /// 把路由名收编到插件命名空间
    /// </summary>
    /// <remarks>
    /// 插件只写短名，大脑按归属插件标识拼成插件内唯一的名字。
    /// 链接生成按同一规则拼名，解析不到时回退短名。
    /// </remarks>
    /// <param name="model">路由模型，空或未声明名字时不做处理</param>
    /// <param name="pluginId">归属插件标识</param>
    private static void QualifyRouteName(AttributeRouteModel? model, string pluginId)
    {
        if (model?.Name is not { Length: > 0 } name)
        {
            return;
        }

        model.Name = FurionPluginCodeQualifier.Qualify(pluginId, name);
    }

    /// <summary>
    /// 按权限声明特性推导动作所需完整权限标识
    /// </summary>
    /// <remarks>
    /// 动作级声明覆盖类级声明，均无声明时返回空。
    /// 插件只写业务短码，完整权限码按归属插件标识拼接。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="action">动作模型</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>所需完整权限标识，无声明时为空</returns>
    private static string? ResolvePermission(ControllerModel controller, ActionModel action, string pluginId)
    {
        var actionPermission = action.Attributes.OfType<FurionPermissionAttribute>().FirstOrDefault()?.Permission;
        if (!string.IsNullOrWhiteSpace(actionPermission))
        {
            return FurionPluginCodeQualifier.Qualify(pluginId, actionPermission);
        }

        var controllerPermission =
            controller.Attributes.OfType<FurionPermissionAttribute>().FirstOrDefault()?.Permission;
        return string.IsNullOrWhiteSpace(controllerPermission)
            ? null
            : FurionPluginCodeQualifier.Qualify(pluginId, controllerPermission);
    }

    /// <summary>
    /// 把动作或控制器声明的接受域补进端点元数据
    /// </summary>
    /// <remarks>
    /// 动作声明优先于控制器声明。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="action">动作模型</param>
    /// <param name="selector">端点选择器模型</param>
    private static void ApplyRealm(ControllerModel controller, ActionModel action, SelectorModel selector)
    {
        var realm = action.Attributes.OfType<FurionRealmAttribute>().FirstOrDefault()
            ?? controller.Attributes.OfType<FurionRealmAttribute>().FirstOrDefault();
        if (realm is not null && selector.EndpointMetadata.OfType<FurionRealmAttribute>().Any() is false)
        {
            selector.EndpointMetadata.Add(realm);
        }
    }

    /// <summary>
    /// 把类级路由模板前置插件公开前缀
    /// </summary>
    /// <param name="routeModel">路由模型</param>
    /// <param name="prefixBody">不含前导斜杠的插件公开前缀，如 <c>furion/demo</c></param>
    /// <exception cref="FurionPluginRoutePrefixException">模板已手写公开前缀时抛出</exception>
    private static void Prefixize(AttributeRouteModel routeModel, string prefixBody)
    {
        var (_, body) = SplitAbsolute(routeModel.Template!);
        EnsureNotAlreadyPrefixed(body, prefixBody, routeModel.Template!);
        routeModel.Template = "/" + prefixBody + "/" + body.TrimStart('/');
    }

    /// <summary>
    /// 拆分模板的绝对前导符
    /// </summary>
    /// <remarks>
    /// 以 <c>~/</c> 或斜杠开头的模板为绝对路由，不与类级路由组合。
    /// </remarks>
    /// <param name="template">路由模板</param>
    /// <returns>是否绝对路由与去掉前导符后的模板主体</returns>
    private static (bool Absolute, string Body) SplitAbsolute(string template)
    {
        if (template.StartsWith("~/", StringComparison.Ordinal))
        {
            return (true, template[2..]);
        }

        return template.StartsWith('/') ? (true, template[1..]) : (false, template);
    }

    /// <summary>
    /// 校验模板主体未手写插件公开前缀
    /// </summary>
    /// <remarks>
    /// 模板已带完整前缀时报错，不生成两段前缀。
    /// </remarks>
    /// <param name="body">去掉前导符后的模板主体</param>
    /// <param name="prefixBody">不含前导斜杠的插件公开前缀</param>
    /// <param name="display">原始模板，异常信息中显示</param>
    /// <exception cref="FurionPluginRoutePrefixException">主体已按段边界携带公开前缀时抛出</exception>
    private static void EnsureNotAlreadyPrefixed(string body, string prefixBody, string display)
    {
        if (body.Equals(prefixBody, StringComparison.OrdinalIgnoreCase)
            || body.StartsWith(prefixBody + "/", StringComparison.OrdinalIgnoreCase))
        {
            throw new FurionPluginRoutePrefixException(
                $"Controller route '{display}' already carries the plugin route prefix '/{prefixBody}'.");
        }
    }

    /// <summary>
    /// 解析控制器路由段
    /// </summary>
    /// <remarks>
    /// 剥离后为空时用原类名，不生成空段。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="marker">标记特性</param>
    /// <returns>路由段</returns>
    private string ResolveRouteSegment(ControllerModel controller, FurionControllerAttribute marker)
    {
        if (!string.IsNullOrWhiteSpace(marker.Name))
        {
            return marker.Name;
        }

        var name = controller.ControllerType.Name;
        var segment = StripRouteSuffixes(name, _options.RouteSuffixes);
        return segment.Length > 0 ? segment : name;
    }

    /// <summary>
    /// 剥离类名尾缀
    /// </summary>
    /// <remarks>
    /// 按最长后缀逐个精确剥离，不做大小写或复数猜测。
    /// </remarks>
    /// <param name="name">类名</param>
    /// <param name="suffixes">尾缀集合</param>
    /// <returns>剥离结果，可能为空</returns>
    private static string StripRouteSuffixes(string name, IReadOnlyList<string> suffixes)
    {
        var ordered = suffixes.OrderByDescending(static suffix => suffix.Length).ToArray();
        var segment = name;
        while (true)
        {
            var matched = ordered.FirstOrDefault(suffix => segment.EndsWith(suffix, StringComparison.Ordinal));
            if (matched is null)
            {
                return segment;
            }

            segment = segment[..^matched.Length];
        }
    }

    /// <summary>
    /// 登记控制器路由段
    /// </summary>
    /// <remarks>
    /// 同段判定不区分大小写，同程序集同段时报错。
    /// </remarks>
    /// <param name="segments">按程序集登记的路由段表</param>
    /// <param name="controller">控制器模型</param>
    /// <param name="template">路由模板</param>
    /// <exception cref="FurionControllerRouteException">同程序集内两个控制器落到同一路由模板时抛出</exception>
    private static void RegisterRouteSegment(Dictionary<Assembly, Dictionary<string, Type>> segments,
        ControllerModel controller, string template)
    {
        var assembly = controller.ControllerType.Assembly;
        if (!segments.TryGetValue(assembly, out var registered))
        {
            registered = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
            segments[assembly] = registered;
        }

        if (registered.TryGetValue(template, out var existing))
        {
            throw new FurionControllerRouteException(
                $"Controller types '{existing.FullName}' and '{controller.ControllerType.FullName}' in assembly '{assembly.GetName().Name}' both resolve to route template '{template}'. Declare an explicit route on one of them or rename it.");
        }

        registered[template] = controller.ControllerType;
    }

    /// <summary>
    /// 补动作的默认路由与谓词
    /// </summary>
    /// <remarks>
    /// 动作没有路由和谓词特性时按方法名前缀补路由与谓词。
    /// 方法名未命中谓词前缀且默认谓词为空时只补路由，不注入谓词。
    /// </remarks>
    /// <param name="action">动作模型</param>
    private void ApplyActionDefaults(ActionModel action)
    {
        if (action.Selectors.Count == 0 || HasExplicitRoute(action.Attributes) || HasExplicitVerb(action.Attributes))
        {
            return;
        }

        var selector = action.Selectors[0];
        selector.AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(_options.ActionRouteTemplate));
        if (ResolveVerb(action.ActionName) is not { } verb)
        {
            return;
        }

        selector.ActionConstraints.Add(new HttpMethodActionConstraint([verb]));
    }

    /// <summary>
    /// 判定是否显式书写路由特性
    /// </summary>
    /// <param name="attributes">模型特性集合</param>
    /// <returns>书写了带模板的路由特性时为真</returns>
    private static bool HasExplicitRoute(IReadOnlyList<object> attributes) => attributes
        .OfType<IRouteTemplateProvider>().Any(static provider => !string.IsNullOrEmpty(provider.Template));

    /// <summary>
    /// 判定是否显式书写谓词特性
    /// </summary>
    /// <param name="attributes">模型特性集合</param>
    /// <returns>书写了带谓词的原生谓词特性时为真</returns>
    private static bool HasExplicitVerb(IReadOnlyList<object> attributes) => attributes
        .OfType<IActionHttpMethodProvider>().Any(static provider => provider.HttpMethods.Any());

    /// <summary>
    /// 解析动作谓词
    /// </summary>
    /// <remarks>
    /// 按方法名最长前缀匹配 HTTP 谓词，忽略大小写，未命中用默认谓词。
    /// 默认谓词为空时返回空，表示不注入谓词约束。
    /// </remarks>
    /// <param name="actionName">动作名</param>
    /// <returns>HTTP 谓词，不注入约束时为空</returns>
    private string? ResolveVerb(string actionName)
    {
        foreach (var pair in _options.VerbMap.OrderByDescending(static pair => pair.Key.Length))
        {
            if (actionName.StartsWith(pair.Key, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        return string.IsNullOrWhiteSpace(_options.DefaultVerb) ? null : _options.DefaultVerb;
    }
}
