// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net.Quic;

namespace Furion.Tests;

/// <summary>
/// 宿主注册面服务类型的归属判定
/// </summary>
/// <remarks>
/// 宿主注册面指插件能从宿主容器拿到的服务清单。
/// 每个服务类型必须归入其中一种归属。
/// </remarks>
internal enum FurionHostSurfaceDisposition
{
    /// <summary>
    /// 运行期拒绝登记
    /// </summary>
    RejectedRuntime,

    /// <summary>
    /// 源码门禁拒绝
    /// </summary>
    RejectedSourceGate,

    /// <summary>
    /// 读取
    /// </summary>
    Read,

    /// <summary>
    /// 合并
    /// </summary>
    Merge,

    /// <summary>
    /// 不适用
    /// </summary>
    NotApplicable
}

/// <summary>
/// 宿主注册面账目中的一条记录
/// </summary>
/// <remarks>
/// 一条记录对应宿主注册面上的一个聚合服务类型。
/// 携带归属判定、理由与登记期告警标记。
/// </remarks>
/// <param name="ServiceTypeName">归一化服务类型名</param>
/// <param name="Disposition">归属判定</param>
/// <param name="Reason">归属理由</param>
/// <param name="GateMarker">源码门禁关键词标记，非源码门禁态为空</param>
/// <param name="WarnsOnRegistration">登记时是否发不会生效告警</param>
internal sealed record FurionHostSurfaceLedgerEntry(string ServiceTypeName, FurionHostSurfaceDisposition Disposition, string Reason, string? GateMarker, bool WarnsOnRegistration);

/// <summary>
/// 宿主注册面服务类型归属的硬编码台账
/// </summary>
/// <remarks>
/// 账目键是归一化服务类型全名，泛型只保留定义名与实参名，去掉程序集限定与版本。
/// 宿主注册面任何新增或移除都会让判据测试失败。
/// 变化项必须归入既有归属或更新理由。
/// </remarks>
internal static class FurionHostSurfaceLedger
{
    /// <summary>
    /// 放行但告警的宿主面服务
    /// </summary>
    private static readonly string[] s_warnedIgnoredServices =
    [
        "Microsoft.AspNetCore.Mvc.ApplicationParts.ApplicationPartManager",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionDescriptorChangeProvider",
        "Microsoft.Extensions.Logging.ILoggerProvider"
    ];

    /// <summary>
    /// 宿主面选项的配置包装前缀
    /// </summary>
    private static readonly string[] s_warnedOptionWrappers =
    [
        "Microsoft.Extensions.Options.IConfigureOptions`1[",
        "Microsoft.Extensions.Options.IPostConfigureOptions`1[",
        "Microsoft.Extensions.Options.IValidateOptions`1[",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1["
    ];

    /// <summary>
    /// 登记期硬拒绝的宿主面管线服务
    /// </summary>
    /// <remarks>
    /// 与 <see cref="FurionHostSurfaceBoundary" /> 的硬拒绝清单一致。
    /// </remarks>
    private static readonly string[] s_runtimeSentinel =
    [
        "Microsoft.AspNetCore.Authentication.IAuthenticationHandlerProvider",
        "Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider",
        "Microsoft.AspNetCore.Authentication.IAuthenticationService",
        "Microsoft.AspNetCore.Cors.Infrastructure.ICorsPolicyProvider",
        "Microsoft.AspNetCore.Cors.Infrastructure.ICorsService",
        "Microsoft.AspNetCore.Hosting.IStartupFilter",
        "Microsoft.AspNetCore.Mvc.Abstractions.IActionDescriptorProvider",
        "Microsoft.AspNetCore.Mvc.ApplicationModels.IApplicationModelProvider",
        "Microsoft.AspNetCore.Mvc.ApplicationModels.IPageApplicationModelPartsProvider",
        "Microsoft.AspNetCore.Mvc.ApplicationModels.IPageApplicationModelProvider",
        "Microsoft.AspNetCore.Mvc.ApplicationModels.IPageRouteModelProvider",
        "Microsoft.AspNetCore.Mvc.Controllers.IControllerActivator",
        "Microsoft.AspNetCore.Mvc.Controllers.IControllerActivatorProvider",
        "Microsoft.AspNetCore.Mvc.Controllers.IControllerFactory",
        "Microsoft.AspNetCore.Mvc.Controllers.IControllerFactoryProvider",
        "Microsoft.AspNetCore.Mvc.Filters.IFilterProvider",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionSelector",
        "Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckService"
    ];

    /// <summary>
    /// MVC 与 Razor 管线类型
    /// </summary>
    /// <remarks>
    /// <c>AddMvc</c> 与 <c>AddRazorPages</c> 命中源码门禁。
    /// <c>AddControllers</c> 与 <c>Configure</c> 泛型调用命中源码门禁。
    /// </remarks>
    private static readonly string[] s_mvcGate =
    [
        "Microsoft.AspNetCore.Mvc.Abstractions.IActionInvokerProvider",
        "Microsoft.AspNetCore.Mvc.ActionConstraints.ActionConstraintCache",
        "Microsoft.AspNetCore.Mvc.ActionConstraints.IActionConstraintProvider",
        "Microsoft.AspNetCore.Mvc.ApiExplorer.IApiDescriptionGroupCollectionProvider",
        "Microsoft.AspNetCore.Mvc.ApiExplorer.IApiDescriptionProvider",
        "Microsoft.AspNetCore.Mvc.ApplicationModels.ApplicationModelFactory",
        "Microsoft.AspNetCore.Mvc.Controllers.IControllerPropertyActivator",
        "Microsoft.AspNetCore.Mvc.Cors.CorsAuthorizationFilter",
        "Microsoft.AspNetCore.Mvc.DataAnnotations.IValidationAttributeAdapterProvider",
        "Microsoft.AspNetCore.Mvc.Filters.DisableRequestSizeLimitFilter",
        "Microsoft.AspNetCore.Mvc.Filters.MiddlewareFilterBuilder",
        "Microsoft.AspNetCore.Mvc.Filters.MiddlewareFilterConfigurationProvider",
        "Microsoft.AspNetCore.Mvc.Filters.PageSaveTempDataPropertyFilter",
        "Microsoft.AspNetCore.Mvc.Filters.RequestFormLimitsFilter",
        "Microsoft.AspNetCore.Mvc.Filters.RequestSizeLimitFilter",
        "Microsoft.AspNetCore.Mvc.Formatters.FormatFilter",
        "Microsoft.AspNetCore.Mvc.IViewComponentHelper",
        "Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionEndpointDataSourceFactory",
        "Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionInvokerCache",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionDescriptorChangeProvider",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionDescriptorCollectionProvider",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionInvokerFactory",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.ContentResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.FileContentResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.FileStreamResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.JsonResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.LocalRedirectResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.ObjectResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.PartialViewResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.PhysicalFileResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.RedirectResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.RedirectToActionResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.RedirectToPageResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.RedirectToRouteResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.ViewComponentResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.ViewResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultExecutor`1[Microsoft.AspNetCore.Mvc.VirtualFileResult]",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IActionResultTypeMapper",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IClientErrorFactory",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IHttpRequestStreamReaderFactory",
        "Microsoft.AspNetCore.Mvc.Infrastructure.IHttpResponseStreamWriterFactory",
        "Microsoft.AspNetCore.Mvc.Infrastructure.ITypeActivatorCache",
        "Microsoft.AspNetCore.Mvc.Infrastructure.OrderedEndpointsSequenceProviderCache",
        "Microsoft.AspNetCore.Mvc.Infrastructure.OutputFormatterSelector",
        "Microsoft.AspNetCore.Mvc.Infrastructure.ProblemDetailsFactory",
        "Microsoft.AspNetCore.Mvc.ModelBinding.IModelBinderFactory",
        "Microsoft.AspNetCore.Mvc.ModelBinding.IModelMetadataProvider",
        "Microsoft.AspNetCore.Mvc.ModelBinding.Metadata.ICompositeMetadataDetailsProvider",
        "Microsoft.AspNetCore.Mvc.ModelBinding.ParameterBinder",
        "Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ClientValidatorCache",
        "Microsoft.AspNetCore.Mvc.ModelBinding.Validation.IObjectModelValidator",
        "Microsoft.AspNetCore.Mvc.Razor.Compilation.IViewCompilerProvider",
        "Microsoft.AspNetCore.Mvc.Razor.IRazorPageActivator",
        "Microsoft.AspNetCore.Mvc.Razor.IRazorPageFactoryProvider",
        "Microsoft.AspNetCore.Mvc.Razor.IRazorViewEngine",
        "Microsoft.AspNetCore.Mvc.Razor.ITagHelperActivator",
        "Microsoft.AspNetCore.Mvc.Razor.ITagHelperFactory",
        "Microsoft.AspNetCore.Mvc.Razor.Infrastructure.TagHelperMemoryCacheProvider",
        "Microsoft.AspNetCore.Mvc.Razor.TagHelpers.ITagHelperComponentManager",
        "Microsoft.AspNetCore.Mvc.Razor.TagHelpers.ITagHelperComponentPropertyActivator",
        "Microsoft.AspNetCore.Mvc.RazorPages.IPageActivatorProvider",
        "Microsoft.AspNetCore.Mvc.RazorPages.IPageFactoryProvider",
        "Microsoft.AspNetCore.Mvc.RazorPages.IPageModelActivatorProvider",
        "Microsoft.AspNetCore.Mvc.RazorPages.IPageModelFactoryProvider",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.DynamicPageEndpointSelectorCache",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.IPageHandlerMethodSelector",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.IPageLoader",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.PageActionEndpointDataSourceFactory",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.PageActionEndpointDataSourceIdProvider",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.PageActionInvokerCache",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.PageLoader",
        "Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.PageResultExecutor",
        "Microsoft.AspNetCore.Mvc.Rendering.IHtmlHelper",
        "Microsoft.AspNetCore.Mvc.Rendering.IHtmlHelper`1[TModel]",
        "Microsoft.AspNetCore.Mvc.Rendering.IJsonHelper",
        "Microsoft.AspNetCore.Mvc.Routing.ActionEndpointFactory",
        "Microsoft.AspNetCore.Mvc.Routing.ControllerActionEndpointDataSourceIdProvider",
        "Microsoft.AspNetCore.Mvc.Routing.DynamicControllerEndpointSelectorCache",
        "Microsoft.AspNetCore.Mvc.Routing.IRequestDelegateFactory",
        "Microsoft.AspNetCore.Mvc.Routing.IUrlHelperFactory",
        "Microsoft.AspNetCore.Mvc.Routing.MvcAttributeRouteHandler",
        "Microsoft.AspNetCore.Mvc.Routing.MvcRouteHandler",
        "Microsoft.AspNetCore.Mvc.Routing.UrlHelperFactory",
        "Microsoft.AspNetCore.Mvc.TagHelpers.Cache.IDistributedCacheTagHelperFormatter",
        "Microsoft.AspNetCore.Mvc.TagHelpers.Cache.IDistributedCacheTagHelperService",
        "Microsoft.AspNetCore.Mvc.TagHelpers.Cache.IDistributedCacheTagHelperStorage",
        "Microsoft.AspNetCore.Mvc.TagHelpers.CacheTagHelperMemoryCacheFactory",
        "Microsoft.AspNetCore.Mvc.ViewComponents.IViewComponentActivator",
        "Microsoft.AspNetCore.Mvc.ViewComponents.IViewComponentDescriptorCollectionProvider",
        "Microsoft.AspNetCore.Mvc.ViewComponents.IViewComponentDescriptorProvider",
        "Microsoft.AspNetCore.Mvc.ViewComponents.IViewComponentFactory",
        "Microsoft.AspNetCore.Mvc.ViewComponents.IViewComponentInvokerFactory",
        "Microsoft.AspNetCore.Mvc.ViewComponents.IViewComponentSelector",
        "Microsoft.AspNetCore.Mvc.ViewComponents.ViewComponentInvokerCache",
        "Microsoft.AspNetCore.Mvc.ViewEngines.ICompositeViewEngine",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.Buffers.IViewBufferScope",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.Filters.AutoValidateAntiforgeryTokenAuthorizationFilter",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.Filters.ControllerSaveTempDataPropertyFilter",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.Filters.SaveTempDataFilter",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.Filters.ValidateAntiforgeryTokenAuthorizationFilter",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.IFileVersionProvider",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.IHtmlGenerator",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.IModelExpressionProvider",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.Infrastructure.TempDataSerializer",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.ModelExpressionProvider",
        "Microsoft.AspNetCore.Mvc.ViewFeatures.ValidationHtmlAttributeProvider",
        "Microsoft.Extensions.DependencyInjection.MvcMarkerService",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Mvc.ApiBehaviorOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Mvc.JsonOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Mvc.MvcOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Mvc.MvcViewOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Mvc.Razor.RazorViewEngineOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Mvc.RazorPages.RazorPagesOptions]",
        "Microsoft.Extensions.Options.IPostConfigureOptions`1[Microsoft.AspNetCore.Mvc.MvcOptions]"
    ];

    /// <summary>
    /// 路由管线类型
    /// </summary>
    /// <remarks>
    /// <c>AddRouting</c> 命中源码门禁。
    /// <c>AddSignalR</c> 会带入部分路由服务类型，运行期不拦。
    /// </remarks>
    private static readonly string[] s_routingGate =
    [
        "Microsoft.AspNetCore.Routing.EndpointDataSource",
        "Microsoft.AspNetCore.Routing.IEndpointAddressScheme`1[Microsoft.AspNetCore.Routing.RouteValuesAddress]",
        "Microsoft.AspNetCore.Routing.IEndpointAddressScheme`1[System.String]",
        "Microsoft.AspNetCore.Routing.IInlineConstraintResolver",
        "Microsoft.AspNetCore.Routing.Internal.DfaGraphWriter",
        "Microsoft.AspNetCore.Routing.LinkParser",
        "Microsoft.AspNetCore.Routing.MatcherPolicy",
        "Microsoft.AspNetCore.Routing.Matching.DataSourceDependentMatcher+Lifetime",
        "Microsoft.AspNetCore.Routing.Matching.DfaMatcherBuilder",
        "Microsoft.AspNetCore.Routing.Matching.EndpointMetadataComparer",
        "Microsoft.AspNetCore.Routing.Matching.EndpointSelector",
        "Microsoft.AspNetCore.Routing.Matching.MatcherFactory",
        "Microsoft.AspNetCore.Routing.ParameterPolicyFactory",
        "Microsoft.AspNetCore.Routing.Patterns.RoutePatternTransformer",
        "Microsoft.AspNetCore.Routing.RoutingMarkerService",
        "Microsoft.AspNetCore.Routing.Template.TemplateBinderFactory",
        "Microsoft.AspNetCore.Routing.Tree.TreeRouteBuilder",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Routing.RouteHandlerOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Routing.RouteOptions]"
    ];

    /// <summary>
    /// 认证管线类型
    /// </summary>
    /// <remarks>
    /// <c>AddAuthentication</c> 命中源码门禁。
    /// </remarks>
    private static readonly string[] s_authenticationGate =
    [
        "Microsoft.AspNetCore.Authentication.IAuthenticationConfigurationProvider",
        "Microsoft.AspNetCore.Authentication.IClaimsTransformation",
        "Microsoft.AspNetCore.Authentication.ISystemClock",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Authentication.AuthenticationOptions]"
    ];

    /// <summary>
    /// 授权管线类型
    /// </summary>
    /// <remarks>
    /// <c>AddAuthorization</c> 命中源码门禁。
    /// <c>AddSignalR</c> 会带入授权服务类型，运行期不拦。
    /// </remarks>
    private static readonly string[] s_authorizationGate =
    [
        "Microsoft.AspNetCore.Authorization.IAuthorizationEvaluator",
        "Microsoft.AspNetCore.Authorization.IAuthorizationHandler",
        "Microsoft.AspNetCore.Authorization.IAuthorizationHandlerContextFactory",
        "Microsoft.AspNetCore.Authorization.IAuthorizationHandlerProvider",
        "Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler",
        "Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider",
        "Microsoft.AspNetCore.Authorization.IAuthorizationService",
        "Microsoft.AspNetCore.Authorization.Policy.AuthorizationPolicyCache",
        "Microsoft.AspNetCore.Authorization.Policy.AuthorizationPolicyMarkerService",
        "Microsoft.AspNetCore.Authorization.Policy.IPolicyEvaluator",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Authorization.AuthorizationOptions]"
    ];

    /// <summary>
    /// 防伪管线类型
    /// </summary>
    /// <remarks>
    /// <c>AddAntiforgery</c> 命中源码门禁。
    /// </remarks>
    private static readonly string[] s_antiforgeryGate =
    [
        "Microsoft.AspNetCore.Antiforgery.IAntiforgery",
        "Microsoft.AspNetCore.Antiforgery.IAntiforgeryAdditionalDataProvider",
        "Microsoft.AspNetCore.Antiforgery.IAntiforgeryTokenGenerator",
        "Microsoft.AspNetCore.Antiforgery.IAntiforgeryTokenSerializer",
        "Microsoft.AspNetCore.Antiforgery.IAntiforgeryTokenStore",
        "Microsoft.AspNetCore.Antiforgery.IClaimUidExtractor",
        "Microsoft.AspNetCore.Antiforgery.ICsrfProtection",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Antiforgery.AntiforgeryOptions]"
    ];

    /// <summary>
    /// 健康检查管线类型
    /// </summary>
    /// <remarks>
    /// <c>AddHealthChecks</c> 命中源码门禁。
    /// </remarks>
    private static readonly string[] s_healthChecksGate =
    [
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckServiceOptions]"
    ];

    /// <summary>
    /// 日志提供器与日志选项类型
    /// </summary>
    /// <remarks>
    /// <c>AddLogging</c> 命中源码门禁。
    /// </remarks>
    private static readonly string[] s_loggingGate =
    [
        "Microsoft.Extensions.Logging.Configuration.ILoggerProviderConfigurationFactory",
        "Microsoft.Extensions.Logging.Configuration.ILoggerProviderConfiguration`1[T]",
        "Microsoft.Extensions.Logging.Configuration.LoggingConfiguration",
        "Microsoft.Extensions.Logging.ILoggerProvider",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.Console.ConsoleFormatterOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.Console.ConsoleLoggerOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.Console.JsonConsoleFormatterOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.Console.SimpleConsoleFormatterOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.LoggerFactoryOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.LoggerFilterOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Logging.Console.ConsoleFormatterOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Logging.Console.ConsoleLoggerOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Logging.Console.JsonConsoleFormatterOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Logging.Console.SimpleConsoleFormatterOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Logging.LoggerFilterOptions]"
    ];

    /// <summary>
    /// 限流选项类型
    /// </summary>
    /// <remarks>
    /// <c>AddRateLimiter</c> 命中源码门禁。
    /// </remarks>
    private static readonly string[] s_rateLimiterGate =
    [
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.RateLimiting.RateLimiterOptions]"
    ];

    /// <summary>
    /// 通用主机选项类型
    /// </summary>
    /// <remarks>
    /// <c>Configure</c> 泛型调用命中源码门禁。
    /// </remarks>
    private static readonly string[] s_hostOptionsGate =
    [
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Hosting.HostOptions]"
    ];

    /// <summary>
    /// 应用部件管理类型
    /// </summary>
    /// <remarks>
    /// <c>ConfigureApplicationPartManager</c> 命中源码门禁。
    /// </remarks>
    private static readonly string[] s_applicationPartsGate =
    [
        "Microsoft.AspNetCore.Mvc.ApplicationParts.ApplicationPartManager"
    ];

    /// <summary>
    /// 托管服务贡献面
    /// </summary>
    private static readonly string[] s_hostedServiceRead =
    [
        "Microsoft.Extensions.Hosting.IHostedService"
    ];

    /// <summary>
    /// 插件可见选项包装
    /// </summary>
    private static readonly string[] s_pluginOptionsRead =
    [
        "Microsoft.Extensions.Options.IOptionsFactory`1[TOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitorCache`1[TOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[TOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[TOptions]",
        "Microsoft.Extensions.Options.IOptions`1[TOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Configuration.FurionConfigurationOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Http.Json.JsonOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.FurionCacheEvictionOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.FurionObservabilityOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.FurionOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.FurionPluginCallOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.FurionPluginHostOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.FurionRequestSecurityOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.Mvc.FurionControllerOptions]",
        "Microsoft.Extensions.Options.IOptions`1[Furion.Modules.FurionModuleOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.FurionCacheEvictionOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.FurionObservabilityOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.FurionOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.FurionPluginCallOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.FurionPluginHostOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.FurionRequestSecurityOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.Mvc.FurionControllerOptions]",
        "Microsoft.Extensions.Options.IOptionsMonitor`1[Furion.Modules.FurionModuleOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.FurionCacheEvictionOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.FurionObservabilityOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.FurionOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.FurionPluginCallOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.FurionPluginHostOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.FurionRequestSecurityOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.Mvc.FurionControllerOptions]",
        "Microsoft.Extensions.Options.IOptionsSnapshot`1[Furion.Modules.FurionModuleOptions]"
    ];

    /// <summary>
    /// 宿主内部只读服务
    /// </summary>
    private static readonly string[] s_internalServiceRead =
    [
        "Furion.Mvc.FurionControllerOptions",
        "Furion.Hosting.PlatformModules.FurionProductionSafetyFacts",
        "Furion.Hosting.PlatformModules.FurionProductionSafetyOptions",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Hosting.PlatformModules.FurionProductionSafetyOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Furion.Hosting.PlatformModules.FurionProductionSafetyOptions]",
        "Furion.Hosting.RateLimiting.FurionIpRateLimiter",
        "Furion.Modules.FurionModuleOptions",
        "Furion.Hosting.Mvc.FurionControllerAuthorizationPolicyCollector",
        "Furion.Web.Endpoints.FurionRootRouteTable",
        "Microsoft.AspNetCore.Http.IProblemDetailsService",
        "Microsoft.AspNetCore.Http.Timeouts.ICancellationTokenLinker"
    ];

    /// <summary>
    /// 配置读取面
    /// </summary>
    private static readonly string[] s_configurationRead =
    [
        "Microsoft.Extensions.Configuration.IConfiguration"
    ];

    /// <summary>
    /// 宿主环境回退读取面
    /// </summary>
    private static readonly string[] s_ambientRead =
    [
        "Furion.Web.Authentication.IFurionAuthenticationGrantAccessor",
        "Microsoft.AspNetCore.DataProtection.IDataProtectionProvider",
        "Microsoft.AspNetCore.Hosting.IWebHostEnvironment",
        "Microsoft.AspNetCore.Http.IHttpContextAccessor",
        "Microsoft.AspNetCore.Routing.LinkGenerator",
        "Microsoft.Extensions.Caching.Distributed.IDistributedCache",
        "Microsoft.Extensions.Caching.Memory.IMemoryCache",
        "Microsoft.Extensions.Hosting.IHostEnvironment",
        "Microsoft.Extensions.Logging.ILoggerFactory",
        "Microsoft.Extensions.Logging.ILogger`1[TCategoryName]",
        "System.Text.Encodings.Web.HtmlEncoder",
        "System.Text.Encodings.Web.JavaScriptEncoder",
        "System.Text.Encodings.Web.UrlEncoder",
        "System.TimeProvider"
    ];

    /// <summary>
    /// 宿主 HTTP 客户端工厂面
    /// </summary>
    private static readonly string[] s_httpClientRead =
    [
        "Microsoft.Extensions.DependencyInjection.DefaultHttpClientConfigurationTracker",
        "Microsoft.Extensions.DependencyInjection.HttpClientMappingRegistry",
        "Microsoft.Extensions.Http.DefaultHttpClientFactory",
        "Microsoft.Extensions.Http.DefaultTypedHttpClientFactory`1+Cache[TClient]",
        "Microsoft.Extensions.Http.HttpMessageHandlerBuilder",
        "Microsoft.Extensions.Http.IHttpMessageHandlerBuilderFilter",
        "Microsoft.Extensions.Http.ITypedHttpClientFactory`1[TClient]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Http.HttpClientFactoryOptions]",
        "System.Net.Http.HttpClient",
        "System.Net.Http.IHttpClientFactory",
        "System.Net.Http.IHttpMessageHandlerFactory"
    ];

    /// <summary>
    /// 事件面
    /// </summary>
    private static readonly string[] s_eventBusRead =
    [
        "Furion.Events.IFurionEventBus"
    ];

    /// <summary>
    /// 大脑观测缓冲面
    /// </summary>
    private static readonly string[] s_observabilityRead =
    [
        "Furion.Diagnostics.IFurionLogBuffer",
        "Furion.Events.IFurionEventBuffer"
    ];

    /// <summary>
    /// 按消费方隔离的宿主契约
    /// </summary>
    private static readonly string[] s_perConsumerRead =
    [
        "Furion.Configuration.IFurionConfigurationWriter",
        "Furion.Tenancy.IFurionTenant"
    ];

    /// <summary>
    /// 大脑注入插件容器的身份面
    /// </summary>
    private static readonly string[] s_identityRead =
    [
        "Furion.Plugins.Scope.IFurionPluginIdentityProvider"
    ];

    /// <summary>
    /// 可枚举扩展面
    /// </summary>
    private static readonly string[] s_enumerableRead =
    [
        "Furion.Plugins.Residue.IFurionPluginResidueProbe",
        "Furion.Plugins.Runtime.IFurionCacheAnchor"
    ];

    /// <summary>
    /// 大脑发布给插件的共享查询面
    /// </summary>
    private static readonly string[] s_brainPublishedRead =
    [
        "Furion.Plugins.Scanning.IFurionPluginTypeScanner"
    ];

    /// <summary>
    /// 宿主服务器与传输内部
    /// </summary>
    private static readonly string[] s_serverNotApplicable =
    [
        "Microsoft.AspNetCore.Connections.IConnectionListenerFactory",
        "Microsoft.AspNetCore.Connections.IMemoryPoolFactory`1[System.Byte]",
        "Microsoft.AspNetCore.Connections.IMultiplexedConnectionListenerFactory",
        "Microsoft.AspNetCore.Hosting.Server.IServer",
        "Microsoft.AspNetCore.Server.Kestrel.Core.HttpsConfigurationService+IInitializer",
        "Microsoft.AspNetCore.Server.Kestrel.Core.IHttpsConfigurationService",
        "Microsoft.AspNetCore.Server.Kestrel.Core.Internal.Infrastructure.IHeartbeatHandler",
        "Microsoft.AspNetCore.Server.Kestrel.Core.Internal.PinnedBlockMemoryPoolFactory",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Server.Kestrel.Transport.NamedPipes.NamedPipeTransportOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Server.Kestrel.Transport.Quic.QuicTransportOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets.SocketTransportOptions]"
    ];

    /// <summary>
    /// 宿主自举期类型
    /// </summary>
    private static readonly string[] s_hostBuildNotApplicable =
    [
        "Microsoft.AspNetCore.Hosting.Builder.IApplicationBuilderFactory",
        "Microsoft.AspNetCore.Hosting.IApplicationLifetime",
        "Microsoft.AspNetCore.Hosting.IHostingEnvironment",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Hosting.GenericWebHostServiceOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.AspNetCore.HostFiltering.HostFilteringOptions]",
        "Microsoft.Extensions.Options.IPostConfigureOptions`1[Microsoft.AspNetCore.HostFiltering.HostFilteringOptions]"
    ];

    /// <summary>
    /// 宿主生命周期面
    /// </summary>
    private static readonly string[] s_hostLifetimeNotApplicable =
    [
        "Microsoft.Extensions.Hosting.HostBuilderContext",
        "Microsoft.Extensions.Hosting.IApplicationLifetime",
        "Microsoft.Extensions.Hosting.IHost",
        "Microsoft.Extensions.Hosting.IHostApplicationLifetime",
        "Microsoft.Extensions.Hosting.IHostLifetime",
        "Microsoft.Extensions.Hosting.IHostingEnvironment"
    ];

    /// <summary>
    /// 宿主 HTTP 管道内部
    /// </summary>
    private static readonly string[] s_httpPipelineNotApplicable =
    [
        "Microsoft.AspNetCore.Http.IHttpContextFactory",
        "Microsoft.AspNetCore.Http.IMiddlewareFactory",
        "Microsoft.AspNetCore.Http.IProblemDetailsWriter",
        "Microsoft.AspNetCore.ResponseCompression.IResponseCompressionProvider",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Builder.ForwardedHeadersOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.ResponseCompression.ResponseCompressionOptions]"
    ];

    /// <summary>
    /// Blazor 与 Razor 组件面
    /// </summary>
    private static readonly string[] s_blazorNotApplicable =
    [
        "Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider",
        "Microsoft.AspNetCore.Components.ComponentsActivitySource",
        "Microsoft.AspNetCore.Components.Endpoints.CacheViewService",
        "Microsoft.AspNetCore.Components.Endpoints.DependencyInjection.EndpointRoutingStateProvider",
        "Microsoft.AspNetCore.Components.Endpoints.EndpointHtmlRenderer",
        "Microsoft.AspNetCore.Components.Endpoints.Forms.ClientValidationCache",
        "Microsoft.AspNetCore.Components.Endpoints.Forms.EndpointAntiforgeryStateProvider",
        "Microsoft.AspNetCore.Components.Endpoints.HttpContextFormDataProvider",
        "Microsoft.AspNetCore.Components.Endpoints.ICacheViewStore",
        "Microsoft.AspNetCore.Components.Endpoints.IComponentPrerenderer",
        "Microsoft.AspNetCore.Components.Endpoints.IRazorComponentEndpointInvoker",
        "Microsoft.AspNetCore.Components.Endpoints.IStoredDataSerializer",
        "Microsoft.AspNetCore.Components.Endpoints.ITempDataProvider",
        "Microsoft.AspNetCore.Components.Endpoints.RazorComponentEndpointFactory",
        "Microsoft.AspNetCore.Components.Endpoints.RazorComponentsMarkerService",
        "Microsoft.AspNetCore.Components.Endpoints.ResourcePreloadService",
        "Microsoft.AspNetCore.Components.Endpoints.ServerComponentSerializer",
        "Microsoft.AspNetCore.Components.Endpoints.SessionCascadingValueSupplier",
        "Microsoft.AspNetCore.Components.Endpoints.TempDataCascadingValueSupplier",
        "Microsoft.AspNetCore.Components.Endpoints.TempDataService",
        "Microsoft.AspNetCore.Components.Endpoints.WebAssemblyComponentSerializer",
        "Microsoft.AspNetCore.Components.Forms.AntiforgeryStateProvider",
        "Microsoft.AspNetCore.Components.Forms.ClientValidationProvider",
        "Microsoft.AspNetCore.Components.Forms.Mapping.IFormValueMapper",
        "Microsoft.AspNetCore.Components.ICascadingValueSupplier",
        "Microsoft.AspNetCore.Components.IPersistentServiceRegistration",
        "Microsoft.AspNetCore.Components.Infrastructure.ComponentStatePersistenceManager",
        "Microsoft.AspNetCore.Components.Infrastructure.RazorComponentEndpointDataSourceFactory",
        "Microsoft.AspNetCore.Components.Infrastructure.RegisteredPersistentServiceRegistrationCollection",
        "Microsoft.AspNetCore.Components.NavigationManager",
        "Microsoft.AspNetCore.Components.PersistentComponentState",
        "Microsoft.AspNetCore.Components.ResourceCollectionProvider",
        "Microsoft.AspNetCore.Components.Routing.INavigationInterception",
        "Microsoft.AspNetCore.Components.Routing.IRoutingStateProvider",
        "Microsoft.AspNetCore.Components.Routing.IScrollToLocationHash",
        "Microsoft.AspNetCore.Components.Web.IErrorBoundaryLogger",
        "Microsoft.Extensions.Caching.Hybrid.IHybridCacheSerializer`1[Microsoft.AspNetCore.Components.SerializedRenderFragment]",
        "Microsoft.Extensions.Options.IPostConfigureOptions`1[Microsoft.AspNetCore.Components.Endpoints.RazorComponentsServiceOptions]",
        "Microsoft.JSInterop.IJSRuntime"
    ];

    /// <summary>
    /// 宿主遥测与诊断基础设施
    /// </summary>
    private static readonly string[] s_telemetryNotApplicable =
    [
        "Microsoft.AspNetCore.Authentication.AuthenticationMetrics",
        "Microsoft.AspNetCore.Authorization.AuthorizationMetrics",
        "Microsoft.AspNetCore.Components.ComponentsMetrics",
        "Microsoft.AspNetCore.Hosting.HostingMetrics",
        "Microsoft.AspNetCore.MemoryPoolMetrics",
        "Microsoft.AspNetCore.RateLimiting.RateLimitingMetrics",
        "Microsoft.AspNetCore.Routing.RoutingMetrics",
        "Microsoft.AspNetCore.Server.Kestrel.Core.Internal.Infrastructure.KestrelMetrics",
        "Microsoft.Extensions.Diagnostics.Metrics.Configuration.IMetricListenerConfigurationFactory",
        "Microsoft.Extensions.Diagnostics.Metrics.Configuration.MetricsConfiguration",
        "Microsoft.Extensions.Diagnostics.Metrics.MetricsSubscriptionManager",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.DependencyInjection.MetricsServiceExtensions+NoOpOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Diagnostics.Metrics.MetricsOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Diagnostics.Metrics.MetricsOptions]",
        "System.Diagnostics.ActivitySource",
        "System.Diagnostics.DiagnosticListener",
        "System.Diagnostics.DiagnosticSource",
        "System.Diagnostics.DistributedContextPropagator",
        "System.Diagnostics.Metrics.IMeterFactory"
    ];

    /// <summary>
    /// 宿主密钥环内部
    /// </summary>
    private static readonly string[] s_dataProtectionNotApplicable =
    [
        "Microsoft.AspNetCore.DataProtection.IRegistryPolicyResolver",
        "Microsoft.AspNetCore.DataProtection.Infrastructure.IApplicationDiscriminator",
        "Microsoft.AspNetCore.DataProtection.Internal.IActivator",
        "Microsoft.AspNetCore.DataProtection.KeyManagement.IKeyManager",
        "Microsoft.AspNetCore.DataProtection.KeyManagement.Internal.IDefaultKeyResolver",
        "Microsoft.AspNetCore.DataProtection.KeyManagement.Internal.IKeyRingProvider",
        "Microsoft.AspNetCore.DataProtection.XmlEncryption.ICertificateResolver",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.DataProtection.DataProtectionOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions]",
        "Microsoft.Extensions.Options.IPostConfigureOptions`1[Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions]"
    ];

    /// <summary>
    /// 大脑平台控制面单例
    /// </summary>
    private static readonly string[] s_brainControlNotApplicable =
    [
        "Furion.Configuration.FurionConfigurationReleaser",
        "Furion.Configuration.IFurionConfigurationStore",
        "Furion.Diagnostics.FurionEvictionObserver",
        "Furion.Diagnostics.FurionLogBuffer",
        "Furion.Discovery.FurionDiscoveryHub",
        "Furion.Discovery.FurionDiscoveryOptions",
        "Furion.Discovery.FurionDiscoveryStore",
        "Furion.Discovery.IFurionDiscoveryStore",
        "Furion.Events.FurionEventBuffer",
        "Furion.Events.FurionEventBus",
        "Furion.Events.FurionEventOptions",
        "Furion.FurionBrainMarker",
        "Furion.Health.FurionPluginHealthCheckExecutor",
        "Furion.Health.FurionPluginHealthCheckRegistry",
        "Furion.Health.FurionPluginHealthQuery",
        "Furion.Health.FurionPluginsHealthCheck",
        "Furion.FurionCacheEvictionOptions",
        "Furion.FurionObservabilityOptions",
        "Furion.FurionOptions",
        "Furion.FurionPluginCallOptions",
        "Furion.FurionPluginHostOptions",
        "Furion.FurionRequestSecurityOptions",
        "Furion.Hosting.IFurionHostLifecycle",
        "Furion.Hosting.IFurionHostProcessControl",
        "Furion.Hosting.Mvc.FurionActionDescriptorChangeProvider",
        "Furion.Hosting.Mvc.FurionControllerConvention",
        "Furion.Hosting.Mvc.IFurionControllerPluginProvider",
        "Furion.Hosting.Mvc.Pages.FurionPageRouteModelProvider",
        "Furion.Hosting.Mvc.Views.FurionPluginViewLocationExpander",
        "Furion.Hosting.PlatformModules.FurionHostRequestActivity",
        "Furion.Modules.Activation.FurionPluginPipelineTable",
        "Furion.Modules.FurionModuleComposition",
        "Furion.Modules.IFurionModuleSnapshot",
        "Furion.Plugins.Development.FurionDeveloperPluginResolutionCache",
        "Furion.Plugins.Manifest.Localization.IFurionManifestLocalizer",
        "Furion.Plugins.Feeds.IFurionPluginFeedAdministration",
        "Furion.Plugins.Packaging.IFurionPackageSignature",
        "Furion.Plugins.Packaging.IFurionPackageTrustStore",
        "Furion.Plugins.Registry.FurionPendingLedger",
        "Furion.Plugins.Registry.FurionPluginReclaimer",
        "Furion.Plugins.Registry.IFurionPluginAdministration",
        "Furion.Plugins.Registry.IFurionPluginLifecycleAdministration",
        "Furion.Plugins.Registry.IFurionPluginQuery",
        "Furion.Plugins.Registry.IFurionPluginLifecycleOperations",
        "Furion.Plugins.Registry.IFurionPluginProcessObservation",
        "Furion.Plugins.Registry.IFurionPluginRuntimeObservationAdministration",
        "Furion.Plugins.Registry.IFurionPluginTrustAdministration",
        "Furion.Plugins.Registry.FurionPluginAdministrationBoundary",
        "Furion.Plugins.Registry.IFurionPluginCatalog",
        "Furion.Plugins.Registry.IFurionPluginRegistry",
        "Furion.Plugins.Residue.FurionPluginResidueDiagnoser",
        "Furion.Plugins.Runtime.ExternalProcess.FurionExternalProcessHost",
        "Furion.Plugins.Runtime.FurionPluginRuntimeHost",
        "Furion.Plugins.Runtime.IFurionProcessIoObservation",
        "Furion.Plugins.Runtime.IFurionProcessRuntimeObservation",
        "Furion.Plugins.Runtime.FurionStartupBannerState",
        "Furion.Plugins.Runtime.IFurionPluginHost",
        "Furion.Plugins.Runtime.FurionStartupNoticeCollector",
        "Furion.Plugins.Scope.FurionCrossPluginResolver",
        "Furion.Plugins.Scope.FurionDynamicServiceRegistry",
        "Furion.Plugins.Scope.FurionHostServiceLifetimes",
        "Furion.Plugins.Storage.IFurionPluginStorage",
        "Furion.Plugins.Storage.IFurionPluginStore",
        "Furion.Tenancy.FurionTenant",
        "Furion.Tenancy.IFurionTenantResolver",
        "Furion.Watchdog.FurionWatchdogMonitorStore",
        "Furion.Watchdog.FurionWatchdogOptions",
        "Furion.Watchdog.IFurionWatchdogMonitorStore",
        "Furion.Web.Authentication.FurionAuthenticationGrantAccessor",
        "Furion.Web.Authentication.FurionBearerAuthenticationHandler",
        "Furion.Web.Authentication.FurionExternalLoginStateProtector",
        "Furion.Web.Authentication.FurionExternalLoginExchangeStore",
        "Furion.Web.Authentication.FurionProviderAuthenticationHandler",
        "Furion.Web.Authentication.FurionProviderLoginRegistry",
        "Furion.Web.Endpoints.FurionPluginEndpointDataSource",
        "Furion.Web.Frontend.FurionAdminMountFileProvider",
        "Furion.Web.Frontend.FurionFrontendScriptCatalog",
        "Furion.Web.Frontend.FurionFrontendScriptReleaser",
        "Furion.Web.Frontend.FurionPluginMountFileProvider",
        "Furion.Web.Frontend.FurionRootMountFallback",
        "Furion.Web.Frontend.FurionPluginHtmlBaseFileProvider",
        "Furion.Web.Frontend.FurionRootMountFileProvider",
        "Furion.Web.Pipeline.FurionPluginRequestTracker",
        "Furion.Web.Pipeline.FurionPluginCallNonceStore",
        "Furion.Web.Pipeline.FurionRequestSignatureNonceStore",
        "Furion.Web.PluginCall.FurionPluginCallDepth",
        "Furion.Web.PluginCall.FurionPluginCallKey",
        "Furion.Web.PluginCall.FurionPluginCallRetryHandler",
        "Furion.Web.PluginCall.FurionPluginEndpointClientFactory"
    ];

    /// <summary>
    /// 大脑控制面选项
    /// </summary>
    private static readonly string[] s_brainOptionsNotApplicable =
    [
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Discovery.FurionDiscoveryOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Events.FurionEventOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Tenancy.FurionTenantOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Watchdog.FurionWatchdogOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Web.Authentication.FurionBearerOptions]",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Furion.Web.Authentication.FurionProviderAuthenticationOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Furion.Discovery.FurionDiscoveryOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Furion.Events.FurionEventOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Furion.Tenancy.FurionTenantOptions]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Furion.Watchdog.FurionWatchdogOptions]",
        "Microsoft.Extensions.Options.IPostConfigureOptions`1[Furion.Web.Authentication.FurionBearerOptions]",
        "Microsoft.Extensions.Options.IPostConfigureOptions`1[Furion.Web.Authentication.FurionProviderAuthenticationOptions]",
        "Microsoft.Extensions.Options.IValidateOptions`1[Furion.Web.Authentication.FurionBearerOptions]",
        "Microsoft.Extensions.Options.IValidateOptions`1[Furion.Web.Authentication.FurionProviderAuthenticationOptions]"
    ];

    /// <summary>
    /// 选项基础设施类型
    /// </summary>
    private static readonly string[] s_optionsInfraNotApplicable =
    [
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions]",
        "Microsoft.Extensions.Options.IStartupValidator",
        "Microsoft.Extensions.Options.IAsyncStartupValidator",
        "Microsoft.Extensions.Options.StartupValidator",
        "Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.EventLog.EventLogSettings]",
        "Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Logging.EventLog.EventLogSettings]"
    ];

    /// <summary>
    /// 宿主运行时基础设施类型
    /// </summary>
    private static readonly string[] s_infraNotApplicable =
    [
        "Microsoft.Extensions.ObjectPool.ObjectPoolProvider",
        "Microsoft.Extensions.ObjectPool.ObjectPool`1[Microsoft.AspNetCore.Routing.UriBuildingContext]",
        "System.Buffers.ArrayPool`1[Microsoft.AspNetCore.Mvc.ViewFeatures.Buffers.ViewBufferValue]",
        "System.Buffers.ArrayPool`1[System.Byte]",
        "System.Buffers.ArrayPool`1[System.Char]"
    ];

    /// <summary>
    /// 宿主日志输出格式化面
    /// </summary>
    private static readonly string[] s_loggingConsoleNotApplicable =
    [
        "Microsoft.Extensions.Logging.Console.ConsoleFormatter",
        "Microsoft.Extensions.Logging.EventSource.LoggingEventSource"
    ];

    /// <summary>
    /// 平台条件注册类型在当前平台是否应存在
    /// </summary>
    /// <remarks>
    /// 这些类型由 ASP.NET Core 按操作系统或原生传输能力条件注册。
    /// 多路复用监听随 QUIC 能力注册。
    /// 注册表策略与命名管道传输仅 Windows 注册。
    /// </remarks>
    private static readonly Dictionary<string, Func<bool>> s_platformExpectation = new(StringComparer.Ordinal)
    {
        ["Microsoft.AspNetCore.Connections.IMultiplexedConnectionListenerFactory"] = static () => QuicListener.IsSupported,
        ["Microsoft.AspNetCore.DataProtection.IRegistryPolicyResolver"] = static () => OperatingSystem.IsWindows(),
        ["Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.AspNetCore.Server.Kestrel.Transport.NamedPipes.NamedPipeTransportOptions]"] = static () => OperatingSystem.IsWindows(),
        ["Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Logging.EventLog.EventLogSettings]"] = static () => OperatingSystem.IsWindows(),
        ["Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[Microsoft.Extensions.Logging.EventLog.EventLogSettings]"] = static () => OperatingSystem.IsWindows()
    };

    /// <summary>
    /// 账目，键为归一化服务类型名
    /// </summary>
    internal static IReadOnlyDictionary<string, FurionHostSurfaceLedgerEntry> Entries { get; } = Build();

    /// <summary>
    /// 归一化类型名
    /// </summary>
    /// <remarks>
    /// 泛型实参递归归一化，去掉程序集限定与版本。
    /// </remarks>
    /// <param name="type">服务类型</param>
    /// <returns>不含程序集限定与版本的归一化全名</returns>
    internal static string Describe(Type type)
    {
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            var name = definition.FullName ?? definition.Name;
            var arguments = string.Join(", ", type.GetGenericArguments().Select(Describe));
            return name + "[" + arguments + "]";
        }

        return type.FullName ?? type.Name;
    }

    /// <summary>
    /// 判断账目条目在当前平台是否应注册
    /// </summary>
    /// <remarks>
    /// 非平台条件条目恒应注册。
    /// 条件条目按当前操作系统与传输能力判定。
    /// </remarks>
    /// <param name="key">归一化服务类型名</param>
    /// <returns>当前平台应注册时为真</returns>
    internal static bool IsExpectedOnCurrentPlatform(string key)
        => !s_platformExpectation.TryGetValue(key, out var expected) || expected();

    /// <summary>
    /// 构建账目
    /// </summary>
    /// <returns>按归一化类型名索引的账目</returns>
    private static Dictionary<string, FurionHostSurfaceLedgerEntry> Build()
    {
        var entries = new Dictionary<string, FurionHostSurfaceLedgerEntry>(StringComparer.Ordinal);
        Add(entries, FurionHostSurfaceDisposition.RejectedRuntime, "登记期哨兵，命中即按 plugin.host_pipeline_service_forbidden 拒绝", null, s_runtimeSentinel);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "AddMvc", s_mvcGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行", "AddRouting", s_routingGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "AddAuthentication", s_authenticationGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "AddAuthorization", s_authorizationGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "AddAntiforgery", s_antiforgeryGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "AddHealthChecks", s_healthChecksGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "AddLogging", s_loggingGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "AddRateLimiter", s_rateLimiterGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "HostOptions", s_hostOptionsGate);
        Add(entries, FurionHostSurfaceDisposition.RejectedSourceGate, "源码门禁，显式宿主面调用命中即失败，运行期放行并对命中项告警", "ConfigureApplicationPartManager", s_applicationPartsGate);
        Add(entries, FurionHostSurfaceDisposition.Merge, "受支持的托管服务贡献面，经 FurionPluginHostedServiceBridge 启停", null, s_hostedServiceRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "受支持的插件选项包装，实现 IFurionPluginOptions 的类型经 IOptions 三态读宿主生效值", null, s_pluginOptionsRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "宿主内部只读服务，插件可经原生 DI 解析但不得注册替换", null, s_internalServiceRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "配置读取面，插件选项经 Furion:Plugins:<插件id> 绑定", null, s_configurationRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "宿主环境回退读取面，插件经受限视图读取宿主实例", null, s_ambientRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "宿主 HTTP 客户端工厂面，插件经受限视图回退读取", null, s_httpClientRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "事件面，插件订阅与按插件归属发布", null, s_eventBusRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "大脑观测缓冲面，按消费方发布给插件", null, s_observabilityRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "按消费方隔离的宿主契约，插件按消费方各拿一份", null, s_perConsumerRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "大脑注入插件容器的身份面，只解析本插件身份", null, s_identityRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "可枚举扩展面，插件实现随宿主容器注册", null, s_enumerableRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "大脑发布给插件的共享查询面，经桥接解析", null, s_brainPublishedRead);
        Add(entries, FurionHostSurfaceDisposition.Read, "大脑发布的全局配置与前端脚本注入管理面，管理控制台插件检视与写入", null, new[] { "Furion.Configuration.IFurionConfigurationAdministration", "Furion.Configuration.IFurionPluginConfigurationAdministration", "Furion.Web.Frontend.IFurionFrontendScriptAdministration" });
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主服务器与传输内部，服务器由宿主独占，插件没有登记点", null, s_serverNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主自举期类型，插件激活时宿主面已固定，插件没有登记点", null, s_hostBuildNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主生命周期面，插件经大脑生命周期契约参与，不注册本类型", null, s_hostLifetimeNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主 HTTP 管道内部，插件经 IFurionModulePipeline 贡献中间件", null, s_httpPipelineNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "Blazor 与 Razor Components 无契约、无实现、无登记点", null, s_blazorNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主遥测与诊断基础设施，插件注册不构成宿主面贡献", null, s_telemetryNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主密钥环由宿主独占，插件经受限视图读取宿主实例", null, s_dataProtectionNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "大脑平台控制面单例，插件容器内同名注册是插件自有实例，不构成宿主面贡献", null, s_brainControlNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "大脑控制面选项，宿主自举期绑定，插件注册不构成宿主面贡献", null, s_brainOptionsNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.Read, "冻结选项包装，平台选项由宿主自举期绑定并只读提供给插件解析，插件不得替换", null,
        [
            "Furion.Hosting.FurionFrozenOptions`1[Furion.FurionCacheEvictionOptions]",
            "Furion.Hosting.FurionFrozenOptions`1[Furion.FurionObservabilityOptions]",
            "Furion.Hosting.FurionFrozenOptions`1[Furion.FurionOptions]",
            "Furion.Hosting.FurionFrozenOptions`1[Furion.FurionPluginCallOptions]",
            "Furion.Hosting.FurionFrozenOptions`1[Furion.FurionPluginHostOptions]",
            "Furion.Hosting.FurionFrozenOptions`1[Furion.FurionRequestSecurityOptions]",
            "Furion.Hosting.FurionFrozenOptions`1[Furion.Modules.FurionModuleOptions]",
            "Furion.Hosting.FurionFrozenOptions`1[Furion.Mvc.FurionControllerOptions]"
        ]);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "选项基础设施类型，插件注册不构成宿主面贡献", null, s_optionsInfraNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主运行时基础设施类型，插件注册不构成宿主面贡献", null, s_infraNotApplicable);
        Add(entries, FurionHostSurfaceDisposition.NotApplicable, "宿主日志输出格式化面，插件注册不构成宿主面贡献", null, s_loggingConsoleNotApplicable);
        return entries;
    }

    /// <summary>
    /// 写入一组同归属的服务类型
    /// </summary>
    /// <param name="entries">账目</param>
    /// <param name="disposition">四态归属</param>
    /// <param name="reason">归属理由</param>
    /// <param name="gateMarker">源码门禁关键词标记，无门禁为空</param>
    /// <param name="names">归一化服务类型名</param>
    /// <exception cref="InvalidOperationException">同一类型重复登记时抛出</exception>
    private static void Add(Dictionary<string, FurionHostSurfaceLedgerEntry> entries, FurionHostSurfaceDisposition disposition, string reason, string? gateMarker, string[] names)
    {
        foreach (var name in names)
        {
            var entry = new FurionHostSurfaceLedgerEntry(name, disposition, reason, gateMarker, WarnsOnRegistration(name, disposition));
            if (!entries.TryAdd(name, entry))
            {
                throw new InvalidOperationException($"Duplicate host surface ledger entry '{name}'.");
            }
        }
    }

    /// <summary>
    /// 判断账目条目在登记期是否发不会生效告警
    /// </summary>
    /// <remarks>
    /// 只有源码门禁态里会被受支持的第三方库带入的类型才告警。
    /// 其余门禁项由源码门禁拦下，运行期保持安静。
    /// </remarks>
    /// <param name="name">归一化服务类型名</param>
    /// <param name="disposition">四态归属</param>
    /// <returns>登记时告警返回真</returns>
    private static bool WarnsOnRegistration(string name, FurionHostSurfaceDisposition disposition)
    {
        if (disposition != FurionHostSurfaceDisposition.RejectedSourceGate)
        {
            return false;
        }

        if (Array.IndexOf(s_warnedIgnoredServices, name) >= 0)
        {
            return true;
        }

        foreach (var prefix in s_warnedOptionWrappers)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
