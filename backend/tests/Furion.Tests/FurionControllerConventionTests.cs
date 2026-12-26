// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 原生控制器应用模型约定测试
/// </summary>
/// <remarks>
/// 路由段由类名剥离尾缀生成，显式特性不被干预。
/// 授权策略可达性在宿主启动阶段异步校验，模型构建只收集待校验项。
/// </remarks>
public sealed class FurionControllerConventionTests
{
    /// <summary>
    /// 验证空参数被拒绝
    /// </summary>
    [Test]
    public async Task NullArgs_Throw()
    {
        var exception = (await Assert.That(() => new FurionControllerConvention(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("options");

        var convention = CreateConvention(new FurionOptions());
        var exception2 = (await Assert.That(() => convention.OnProvidersExecuting(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("context");
        var exception3 = (await Assert.That(() => convention.Apply(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("model");
    }

    /// <summary>
    /// 验证提供器次序落在原生两提供器之间
    /// </summary>
    [Test]
    public async Task Order_SitsBetweenNativeProviders()
    {
        await Assert.That(CreateConvention(new FurionOptions()).Order).IsEqualTo(-950);
    }

    /// <summary>
    /// 验证标记类注入 API 控制器语义与控制器路由
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_MarkedController_GetsApiControllerAndRoute()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var original = controller.ControllerName;

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Attributes).Contains(static attribute => attribute is ApiControllerAttribute);
        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("FurionControllerFixture");
        await Assert.That(controller.ControllerName).IsEqualTo(original);
    }

    /// <summary>
    /// 验证未标记控制器分毫不动
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_UnmarkedController_IsUntouched()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerUnmarkedFixture));

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Attributes).DoesNotContain(static attribute => attribute is ApiControllerAttribute);
        await Assert.That(controller.Selectors[0].AttributeRouteModel).IsNull();
    }

    /// <summary>
    /// 验证显式路由与显式 API 控制器均不被覆盖
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_ExplicitAttributes_Win()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute(), new ApiControllerAttribute());
        controller.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute("api/explicit"));

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("api/explicit");
        await Assert.That(controller.Attributes.OfType<ApiControllerAttribute>()).HasSingleItem();
    }

    /// <summary>
    /// 验证动作上的空授权特性保持原样
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_EmptyAuthorize_IsKeptAsWritten()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.Index), new AuthorizeAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        var attribute = (await Assert.That(action.Attributes.OfType<AuthorizeAttribute>()).HasSingleItem())!;
        await Assert.That(string.IsNullOrEmpty(attribute.Policy)).IsTrue().Because("An empty Authorize written by a plugin must stay untouched.");
        await Assert.That(action.Selectors[0].EndpointMetadata.OfType<AuthorizeAttribute>()).DoesNotContain(static authorize => authorize.Policy == FurionDefaults.FurionPolicyName);
    }

    /// <summary>
    /// 验证类名尾缀剥离矩阵
    /// </summary>
    /// <param name="controllerType">控制器类型</param>
    /// <param name="expectedSegment">期望路由段</param>
    [Test]
    [Arguments(typeof(FurionControllerFixture), "FurionControllerFixture")]
    [Arguments(typeof(FurionSuffixUserService), "FurionSuffixUser")]
    [Arguments(typeof(FurionSuffixOrderServices), "FurionSuffixOrder")]
    [Arguments(typeof(FurionSuffixClassicController), "FurionSuffixClassic")]
    [Arguments(typeof(FurionSuffixCaseSERVICE), "FurionSuffixCaseSERVICE")]
    [Arguments(typeof(OrderServicesController), "Order")]
    [Arguments(typeof(ServicesController), "ServicesController")]
    public async Task OnProvidersExecuting_StripsRouteSuffixes(Type controllerType, string expectedSegment)
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(controllerType, new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo(expectedSegment);
    }

    /// <summary>
    /// 验证可替换尾缀集合生效
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_CustomRouteSuffixes_AreUsed()
    {
        var options = new FurionOptions();
        options.Controllers.ClearRouteSuffixes();
        options.Controllers.AddRouteSuffix("Fixture");
        var convention = CreateConvention(options);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("FurionController");
    }

    /// <summary>
    /// 验证剥空回退未剥离的原始类名且绝不生成空段
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_EmptySegment_FallsBackToOriginalName()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(ServicesController), new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo(nameof(ServicesController));
    }

    /// <summary>
    /// 验证同程序集同路由段直接失败
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_SameSegmentInSameAssembly_Throws()
    {
        var convention = CreateConvention(new FurionOptions());
        var first = CreateController(typeof(FurionConflictAlphaService), new FurionControllerAttribute());
        var second = CreateController(typeof(FurionConflictAlphaController), new FurionControllerAttribute());

        var exception = (await Assert.That(() => convention.OnProvidersExecuting(CreateContext(first, second))).ThrowsExactly<FurionControllerRouteException>())!;

        await Assert.That(exception.Code).IsEqualTo("route.controller_conflict");
        await Assert.That(exception.Message).Contains(typeof(FurionConflictAlphaService).FullName!);
        await Assert.That(exception.Message).Contains(typeof(FurionConflictAlphaController).FullName!);
        await Assert.That(exception.Message).Contains("FurionConflictAlpha'");
    }

    /// <summary>
    /// 验证显式路由模板不参与同段冲突判定
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_ExplicitRoutes_DoNotConflict()
    {
        var convention = CreateConvention(new FurionOptions());
        var first = CreateController(typeof(FurionConflictAlphaService), new FurionControllerAttribute());
        var second = CreateController(typeof(FurionConflictAlphaController), new FurionControllerAttribute());
        first.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute("shared"));
        second.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute("shared"));

        convention.OnProvidersExecuting(CreateContext(first, second));

        await Assert.That(first.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("shared");
        await Assert.That(second.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("shared");
    }

    /// <summary>
    /// 验证自定义控制器路由模板的占位由路由段替换
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_CustomControllerRouteTemplate_IsUsed()
    {
        var options = new FurionOptions();
        options.Controllers.ControllerRouteTemplate = "furion/[controller]";
        var convention = CreateConvention(options);
        var controller = CreateController(typeof(FurionSuffixUserService), new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("furion/FurionSuffixUser");
    }

    /// <summary>
    /// 验证插件控制器默认路由被收编到插件公开前缀之下
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginControllerDefaultRoute_IsPrefixed()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/acme-jobs/FurionControllerFixture");
    }

    /// <summary>
    /// 验证插件动作写入内部路由值键
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginControllerAction_WritesInternalPluginRouteValue()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.Index));

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(action.RouteValues[FurionDefaults.PluginRouteValueName]).IsEqualTo("acme-jobs");
        await Assert.That(action.RouteValues.ContainsKey(FurionDefaults.PluginRouteValueName)).IsTrue();
        await Assert.That(action.RouteValues.ContainsKey("pluginId")).IsFalse();
    }

    /// <summary>
    /// 验证管理槽控制器类级路由收编到管理前缀且不带插件标识段
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_AdminMountController_IsPrefixedWithoutPluginId()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-admin", FurionPluginMountSlot.Admin));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/FurionControllerFixture");
    }

    /// <summary>
    /// 验证根槽控制器类级路由保持裸路由段不挂任何前缀
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_RootMountController_StaysAtHostRoot()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-root", FurionPluginMountSlot.Root));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("FurionControllerFixture");
    }

    /// <summary>
    /// 验证根槽控制器动作与最小 API 端点同方法同模板时失败
    /// </summary>
    [Test]
    public async Task Apply_RootControllerConflictingWithMinimalEndpoint_Throws()
    {
        var source = new FurionPluginEndpointDataSource();
        RegisterRootEndpoint(source, "GET", "/home");
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("root-a", FurionPluginMountSlot.Root), source);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new HttpGetAttribute("/home"));
        action.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("/home"));
        action.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint(["GET"]));

        convention.OnProvidersExecuting(CreateContext(controller));
        var exception = (await Assert.That(() => convention.Apply(CreateModel(controller))).ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginRouteMappingConflictCode);
        await Assert.That(exception.Message).Contains("/home");
        await Assert.That(exception.Message).Contains("root-a");
    }

    /// <summary>
    /// 验证两个根前端插件控制器动作路由同方法同模板时启动期失败
    /// </summary>
    [Test]
    public async Task Apply_TwoRootControllersSameRoute_Throws()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("root-a", FurionPluginMountSlot.Root));
        var first = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var firstAction = CreateAction(first, nameof(FurionControllerFixture.GetEcho), new HttpGetAttribute("/home"));
        firstAction.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("/home"));
        firstAction.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint(["GET"]));
        var second = CreateController(typeof(FurionControllerNamedFixture), new FurionControllerAttribute("RenamedRoot"));
        var secondAction = CreateAction(second, nameof(FurionControllerNamedFixture.GetRenamed), new HttpGetAttribute("/home"));
        secondAction.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("/home"));
        secondAction.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint(["GET"]));

        convention.OnProvidersExecuting(CreateContext(first, second));
        var exception = (await Assert.That(() => convention.Apply(CreateModel(first, second))).ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginRouteMappingConflictCode);
    }

    /// <summary>
    /// 验证非根槽控制器不触发根槽冲突检测
    /// </summary>
    [Test]
    public async Task Apply_PluginMountController_DoesNotRunRootConflictDetection()
    {
        var source = new FurionPluginEndpointDataSource();
        RegisterRootEndpoint(source, "GET", "/echo");
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs", FurionPluginMountSlot.Plugin), source);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new HttpGetAttribute("/echo"));
        action.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("/echo"));
        action.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint(["GET"]));

        convention.OnProvidersExecuting(CreateContext(controller));
        convention.Apply(CreateModel(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel?.Template ?? string.Empty).Contains("acme-jobs");
    }

    /// <summary>
    /// 验证不冲突的根槽控制器动作路由可正常建立
    /// </summary>
    [Test]
    public async Task Apply_RootControllerWithoutConflict_Passes()
    {
        var source = new FurionPluginEndpointDataSource();
        RegisterRootEndpoint(source, "GET", "/other");
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("root-a", FurionPluginMountSlot.Root), source);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new HttpGetAttribute("/home"));
        action.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("/home"));
        action.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint(["GET"]));

        convention.OnProvidersExecuting(CreateContext(controller));
        convention.Apply(CreateModel(controller));

        var metadata = action.Selectors[0].EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Single();
        await Assert.That(metadata.PluginId).IsEqualTo("root-a");
    }

    /// <summary>
    /// 注册最小 API 根端点供根槽控制器跨查重
    /// </summary>
    /// <param name="source">插件动态端点数据源</param>
    /// <param name="method">HTTP 谓词</param>
    /// <param name="pattern">完整路由模板</param>
    private static void RegisterRootEndpoint(FurionPluginEndpointDataSource source, string method, string pattern)
    {
        var endpointBuilder = new RouteEndpointBuilder(static _ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0);
        endpointBuilder.Metadata.Add(new HttpMethodMetadata([method]));
        source.Add((RouteEndpoint)endpointBuilder.Build());
    }

    /// <summary>
    /// 验证插件槽控制器类级路由仍带插件标识段
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginMountController_IsPrefixedWithPluginId()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs", FurionPluginMountSlot.Plugin));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/acme-jobs/FurionControllerFixture");
    }

    /// <summary>
    /// 验证插件控制器路由补插件前缀且绝对路由不逃逸
    /// </summary>
    /// <param name="template">控制器声明的路由模板</param>
    [Test]
    [Arguments("api/explicit")]
    [Arguments("/api/explicit")]
    public async Task OnProvidersExecuting_PluginControllerRoute_IsPrefixed(string template)
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        controller.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(template));

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/acme-jobs/api/explicit");
    }

    /// <summary>
    /// 验证插件控制器动作的相对路由在已带前缀的类级路由下组合
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginRelativeActionRoute_CombinesUnderPrefix()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        controller.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute("shop"));
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new HttpGetAttribute("buy"));
        action.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("buy"));

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/acme-jobs/shop");
        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("buy");
    }

    /// <summary>
    /// 验证插件控制器动作的绝对路由不逃逸插件公开前缀
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginAbsoluteActionRoute_DoesNotEscapePrefix()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new HttpGetAttribute("/echo"));
        action.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("/echo"));

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/acme-jobs/echo");
    }

    /// <summary>
    /// 验证插件控制器手写完整公开前缀直接失败，不产生两段前缀
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginRouteAlreadyPrefixed_Throws()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        controller.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute("/furion/acme-jobs/shop"));

        var exception = (await Assert.That(() => convention.OnProvidersExecuting(CreateContext(controller))).ThrowsExactly<FurionPluginRoutePrefixException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginRoutePrefixConflictCode);
    }

    /// <summary>
    /// 验证不同插件的同名控制器路由因公开前缀不同而互不冲突
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_SameSegmentInDifferentPlugins_DoNotConflict()
    {
        var alpha = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("alpha"));
        var beta = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("beta"));
        var alphaController = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var betaController = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());

        alpha.OnProvidersExecuting(CreateContext(alphaController));
        beta.OnProvidersExecuting(CreateContext(betaController));

        await Assert.That(alphaController.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/alpha/FurionControllerFixture");
        await Assert.That(betaController.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/beta/FurionControllerFixture");
    }

    /// <summary>
    /// 验证动作端点携带归属元数据且未标注授权时不挂策略
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginController_CarriesPluginMetadataWithoutImplicitAuthorization()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.OnProvidersExecuting(CreateContext(controller));

        var metadata = action.Selectors[0].EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Single();
        await Assert.That(metadata.PluginId).IsEqualTo("acme-jobs");
        await Assert.That(metadata.Anonymous).IsFalse();
        await Assert.That(action.Selectors[0].EndpointMetadata.OfType<IAuthorizeData>()).IsEmpty();
    }

    /// <summary>
    /// 验证声明权限的插件控制器动作端点挂 Furion 授权策略
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PermissionPluginController_CarriesFurionPolicy()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute(), new FurionPermissionAttribute("jobs.view", "View jobs"));
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.OnProvidersExecuting(CreateContext(controller));

        var policy = action.Selectors[0].EndpointMetadata.OfType<IAuthorizeData>().Single();
        await Assert.That(policy.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
    }

    /// <summary>
    /// 验证控制器声明授权特性时动作端点不再匿名
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_AuthorizedPluginController_IsNotAnonymous()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute(), new AuthorizeAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.OnProvidersExecuting(CreateContext(controller));

        var metadata = action.Selectors[0].EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Single();
        await Assert.That(metadata.Anonymous).IsFalse();
    }

    /// <summary>
    /// 验证动作声明匿名特性时即使控制器要求授权也放行
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_AllowAnonymousAction_StaysAnonymous()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute(), new AuthorizeAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new AllowAnonymousAttribute());

        convention.OnProvidersExecuting(CreateContext(controller));

        var metadata = action.Selectors[0].EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Single();
        await Assert.That(metadata.Anonymous).IsTrue();
    }

    /// <summary>
    /// 验证动作上的绝对路由特性不逃逸插件公开前缀
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginAbsoluteRouteAttributeOnAction_DoesNotEscapePrefix()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new RouteAttribute("/status"));
        action.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new RouteAttribute("/status"));

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/acme-jobs/status");
    }

    /// <summary>
    /// 验证标记名覆盖控制器名并用作路由段
    /// </summary>
    [Test]
    public async Task Apply_MarkerName_OverridesControllerName()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerNamedFixture), new FurionControllerAttribute("Renamed"));

        convention.Apply(CreateModel(controller));

        await Assert.That(controller.ControllerName).IsEqualTo("Renamed");
    }

    /// <summary>
    /// 验证空白标记名不覆盖控制器名
    /// </summary>
    [Test]
    public async Task Apply_BlankMarkerName_KeepsControllerName()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerNamedFixture), new FurionControllerAttribute(" "));
        var original = controller.ControllerName;

        convention.Apply(CreateModel(controller));

        await Assert.That(controller.ControllerName).IsEqualTo(original);
    }

    /// <summary>
    /// 验证未标记控制器名与动作均不被干预
    /// </summary>
    [Test]
    public async Task Apply_UnmarkedController_IsUntouched()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerUnmarkedFixture));
        var action = CreateAction(controller, nameof(FurionControllerUnmarkedFixture.GetUnmarked));

        convention.Apply(CreateModel(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel).IsNull();
        await Assert.That(action.Selectors[0].ActionConstraints).IsEmpty();
    }

    /// <summary>
    /// 验证方法名前缀推断谓词
    /// </summary>
    /// <param name="methodName">方法名</param>
    /// <param name="expectedVerb">期望谓词</param>
    [Test]
    [Arguments(nameof(FurionControllerFixture.GetEcho), "GET")]
    [Arguments(nameof(FurionControllerFixture.FindAll), "GET")]
    [Arguments(nameof(FurionControllerFixture.FetchOne), "GET")]
    [Arguments(nameof(FurionControllerFixture.QueryOne), "GET")]
    [Arguments(nameof(FurionControllerFixture.PostCreate), "POST")]
    [Arguments(nameof(FurionControllerFixture.AddOne), "POST")]
    [Arguments(nameof(FurionControllerFixture.CreateOne), "POST")]
    [Arguments(nameof(FurionControllerFixture.InsertOne), "POST")]
    [Arguments(nameof(FurionControllerFixture.SubmitOne), "POST")]
    [Arguments(nameof(FurionControllerFixture.PutUpdate), "PUT")]
    [Arguments(nameof(FurionControllerFixture.UpdateOne), "PUT")]
    [Arguments(nameof(FurionControllerFixture.DeleteOne), "DELETE")]
    [Arguments(nameof(FurionControllerFixture.RemoveOne), "DELETE")]
    [Arguments(nameof(FurionControllerFixture.ClearAll), "DELETE")]
    [Arguments(nameof(FurionControllerFixture.PatchOne), "PATCH")]
    [Arguments(nameof(FurionControllerFixture.HeadMeta), "HEAD")]
    [Arguments(nameof(FurionControllerFixture.OptionsAll), "OPTIONS")]
    public async Task Apply_ActionWithoutRouteAndVerb_GetsActionRouteAndVerb(string methodName, string expectedVerb)
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, methodName);

        convention.Apply(CreateModel(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("[action]");
        await Assert.That(ResolveVerb(action)).IsEqualTo(expectedVerb);
    }

    /// <summary>
    /// 验证默认谓词为空时未命中前缀的动作不注入谓词约束
    /// </summary>
    [Test]
    public async Task Apply_UnmappedActionWithEmptyDefaultVerb_GetsNoVerbConstraint()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.Whatever));

        convention.Apply(CreateModel(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("[action]");
        await Assert.That(ResolveVerb(action)).IsNull();
    }

    /// <summary>
    /// 验证无谓词约束动作记启动期警告且约束仍为空，匹配语义不变
    /// </summary>
    [Test]
    public async Task Apply_ActionWithoutVerbConstraint_LogsWarningAndKeepsNoConstraint()
    {
        var logger = new RecordingLogger();
        var convention = CreateConvention(new FurionOptions(), logger: logger);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.Whatever));

        convention.Apply(CreateModel(controller));

        await Assert.That(ResolveVerb(action)).IsNull();
        var warning = (await Assert.That(logger.Warnings).HasSingleItem())!;
        await Assert.That(warning).Contains(nameof(FurionControllerFixture));
        await Assert.That(warning).Contains(nameof(FurionControllerFixture.Whatever));
    }

    /// <summary>
    /// 验证有谓词约束动作不记警告
    /// </summary>
    [Test]
    public async Task Apply_ActionWithVerbConstraint_DoesNotWarn()
    {
        var logger = new RecordingLogger();
        var convention = CreateConvention(new FurionOptions(), logger: logger);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        _ = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.Apply(CreateModel(controller));

        await Assert.That(logger.Warnings).IsEmpty();
    }

    /// <summary>
    /// 验证自定义谓词映射表与默认谓词生效
    /// </summary>
    [Test]
    public async Task Apply_CustomVerbMapAndDefaultVerb_AreUsed()
    {
        var options = new FurionOptions();
        options.Controllers.ClearVerbs();
        options.Controllers.SetVerb("Get", "HEAD");
        options.Controllers.DefaultVerb = "OPTIONS";
        var convention = CreateConvention(options);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var mapped = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));
        var unmapped = CreateAction(controller, nameof(FurionControllerFixture.Whatever));

        convention.Apply(CreateModel(controller));

        await Assert.That(ResolveVerb(mapped)).IsEqualTo("HEAD");
        await Assert.That(ResolveVerb(unmapped)).IsEqualTo("OPTIONS");
    }

    /// <summary>
    /// 验证最长前缀优先匹配
    /// </summary>
    [Test]
    public async Task Apply_LongestPrefixWins()
    {
        var options = new FurionOptions();
        options.Controllers.ClearVerbs();
        options.Controllers.SetVerb("Get", "GET");
        options.Controllers.SetVerb("GetEcho", "PUT");
        var convention = CreateConvention(options);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.Apply(CreateModel(controller));

        await Assert.That(ResolveVerb(action)).IsEqualTo("PUT");
    }

    /// <summary>
    /// 验证自定义动作路由模板生效
    /// </summary>
    [Test]
    public async Task Apply_CustomActionRouteTemplate_IsUsed()
    {
        var options = new FurionOptions();
        options.Controllers.ActionRouteTemplate = "do/[action]";
        var convention = CreateConvention(options);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.Apply(CreateModel(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("do/[action]");
    }

    /// <summary>
    /// 验证显式路由特性不被干预
    /// </summary>
    [Test]
    public async Task Apply_ExplicitRoute_IsUntouched()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new HttpGetAttribute("explicit"));
        action.Selectors[0].AttributeRouteModel = new AttributeRouteModel(new HttpGetAttribute("explicit"));
        action.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint(["GET"]));

        convention.Apply(CreateModel(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("explicit");
        await Assert.That(ResolveVerb(action)).IsEqualTo("GET");
    }

    /// <summary>
    /// 验证仅书写谓词特性时路由与谓词均不补齐
    /// </summary>
    [Test]
    public async Task Apply_ExplicitVerbOnly_IsUntouched()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.DeleteOne), new HttpDeleteAttribute());
        action.Selectors[0].ActionConstraints.Add(new HttpMethodActionConstraint(["DELETE"]));

        convention.Apply(CreateModel(controller));

        await Assert.That(action.Selectors[0].AttributeRouteModel).IsNull();
        await Assert.That(ResolveVerb(action)).IsEqualTo("DELETE");
    }

    /// <summary>
    /// 验证无特性动作经两阶段后带上前缀、元数据与谓词
    /// </summary>
    [Test]
    public async Task TwoPhases_PluginInferredAction_CombinesUnderPrefixAndKeepsMetadata()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme-jobs"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.OnProvidersExecuting(CreateContext(controller));
        convention.Apply(CreateModel(controller));

        await Assert.That(controller.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("/furion/acme-jobs/FurionControllerFixture");
        await Assert.That(action.Selectors[0].AttributeRouteModel!.Template).IsEqualTo("[action]");
        await Assert.That(ResolveVerb(action)).IsEqualTo("GET");
        var metadata = action.Selectors[0].EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Single();
        await Assert.That(metadata.PluginId).IsEqualTo("acme-jobs");
    }

    /// <summary>
    /// 验证无可路由选择器的非动作方法不被补成端点且不抛越界
    /// </summary>
    [Test]
    public async Task Apply_ActionWithoutSelectors_IsSkipped()
    {
        var convention = CreateConvention(new FurionOptions());
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var action = CreateAction(controller, nameof(FurionControllerFixture.InternalHelper));
        action.Selectors.Clear();

        convention.Apply(CreateModel(controller));

        await Assert.That(action.Selectors).IsEmpty();
    }

    /// <summary>
    /// 验证插件控制器动作声明超限调用限时被拒绝
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginActionTimeoutAboveUpperBound_IsRejected()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = int.MaxValue });

        var exception = (await Assert.That(() => convention.OnProvidersExecuting(CreateContext(controller)))
            .ThrowsExactly<FurionPluginEndpointTimeoutException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginEndpointInvalidRequestCode);
    }

    /// <summary>
    /// 验证插件控制器动作声明负数调用限时被拒绝
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginActionNegativeTimeout_IsRejected()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = -1 });

        var exception = (await Assert.That(() => convention.OnProvidersExecuting(CreateContext(controller)))
            .ThrowsExactly<FurionPluginEndpointTimeoutException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginEndpointInvalidRequestCode);
    }

    /// <summary>
    /// 验证上限内的插件控制器动作调用限时照常通过
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_PluginActionTimeoutWithinUpperBound_Passes()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = 60 });

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Actions).HasSingleItem();
    }

    /// <summary>
    /// 验证宿主控制器动作声明调用限时不参与校验
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_HostActionTimeout_IsNotValidated()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider(null));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = int.MaxValue });

        convention.OnProvidersExecuting(CreateContext(controller));

        await Assert.That(controller.Actions).HasSingleItem();
    }

    /// <summary>
    /// 创建约定实例
    /// </summary>
    /// <param name="options">大脑配置选项</param>
    /// <param name="pluginProvider">控制器归属插件标识解析，空时按装载上下文解析</param>
    /// <param name="endpointSource">插件动态端点数据源，空时不跨查重</param>
    /// <param name="logger">日志记录器，空时不记日志</param>
    /// <param name="authorizationPolicyProvider">宿主授权策略提供器，空时不校验策略可达性</param>
    /// <returns>约定实例</returns>
    private static FurionControllerConvention CreateConvention(FurionOptions options, IFurionControllerPluginProvider? pluginProvider = null, FurionPluginEndpointDataSource? endpointSource = null, ILogger<FurionControllerConvention>? logger = null, IAuthorizationPolicyProvider? authorizationPolicyProvider = null) => new(Options.Create(options.Controllers), pluginProvider, endpointSource, logger, options, authorizationPolicyProvider);

    /// <summary>
    /// 验证引用不存在的授权策略时模型构建只收集待校验项
    /// </summary>
    /// <remarks>
    /// 策略可达性校验在宿主启动阶段异步完成。
    /// 模型构建不得抛出策略缺失异常。
    /// </remarks>
    [Test]
    public async Task OnProvidersExecuting_PluginControllerUnknownPolicy_DefersToStartupValidation()
    {
        var authorization = new DefaultAuthorizationPolicyProvider(Options.Create(new AuthorizationOptions()));
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"), authorizationPolicyProvider: authorization);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var authorize = new AuthorizeAttribute { Policy = "plugin-only-policy" };
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), authorize);
        action.Selectors[0].EndpointMetadata.Add(authorize);

        convention.OnProvidersExecuting(CreateContext(controller));

        var exception = (await Assert.That(() => convention.ValidateAuthorizationPoliciesAsync()).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.controller.authorization_policy_missing");
        await Assert.That(exception.Message).Contains("plugin-only-policy");
    }

    /// <summary>
    /// 验证授权策略缺失时启动校验给出冻结错误码
    /// </summary>
    /// <remarks>
    /// 模型构建期只收集待校验项。
    /// 启动校验按冻结错误码失败，异常类型为插件操作异常。
    /// </remarks>
    [Test]
    public async Task MissingHostPolicy_FailsWithStableErrorCode()
    {
        var authorization = new DefaultAuthorizationPolicyProvider(Options.Create(new AuthorizationOptions()));
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"), authorizationPolicyProvider: authorization);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var authorize = new AuthorizeAttribute { Policy = "plugin-only-policy" };
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), authorize);
        action.Selectors[0].EndpointMetadata.Add(authorize);

        convention.OnProvidersExecuting(CreateContext(controller));

        var exception = (await Assert.That(() => convention.ValidateAuthorizationPoliciesAsync()).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.controller.authorization_policy_missing");
        await Assert.That(exception.Message).Contains("acme");
        await Assert.That(exception.Message).Contains("plugin-only-policy");
    }

    /// <summary>
    /// 验证引用缺失授权策略时宿主启动失败
    /// </summary>
    /// <remarks>
    /// 启动校验在宿主开始处理请求前完成。
    /// 校验失败阻止宿主启动。
    /// </remarks>
    [Test]
    public async Task StartupHost_MissingHostPolicy_FailsBeforeServing()
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var collector = new FurionControllerAuthorizationPolicyCollector();
        collector.Record("acme", "DemoController", "Index", "plugin-only-policy");
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Development" });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
            builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
            builder.AddFurion(static options => options.PluginHost.DeveloperScanEnabled = false);
            builder.Services.AddSingleton(collector);
            builder.Services.AddSingleton<IAuthorizationPolicyProvider>(new DefaultAuthorizationPolicyProvider(Options.Create(new AuthorizationOptions())));
            builder.Logging.ClearProviders();
            var app = builder.Build();
            app.UseFurion();
            try
            {
                var failure = (await Assert.That(() => app.StartAsync()).ThrowsExactly<FurionPluginOperationException>())!;
                await Assert.That(failure.Code).IsEqualTo("plugin.controller.authorization_policy_missing");
            }
            finally
            {
                await app.DisposeAsync();
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证模型构建不等待异步授权策略提供器
    /// </summary>
    /// <remarks>
    /// 策略提供器返回未完成的异步任务时模型构建立即完成。
    /// 等待提供器由启动阶段的异步校验承担。
    /// </remarks>
    [Test]
    public async Task OnProvidersExecuting_PendingPolicyProvider_DoesNotBlockModelBuild()
    {
        var authorization = new PendingPolicyProvider();
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"), authorizationPolicyProvider: authorization);
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute());
        var authorize = new AuthorizeAttribute { Policy = "plugin-only-policy" };
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), authorize);
        action.Selectors[0].EndpointMetadata.Add(authorize);

        var modelBuild = Task.Run(() => convention.OnProvidersExecuting(CreateContext(controller)));
        var completed = await Task.WhenAny(modelBuild, Task.Delay(TimeSpan.FromSeconds(5)));
        try
        {
            await Assert.That(completed).IsSameReferenceAs(modelBuild).Because("Model building must complete without waiting for the async authorization policy provider.");
            await Assert.That(authorization.GetPolicyCalls).IsEqualTo(0);
        }
        finally
        {
            authorization.Release();
            await modelBuild.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 验证控制器与动作的接受域标注按动作优先进入端点元数据
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_RealmAttribute_ActionOverridesController()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute(), new FurionRealmAttribute(FurionRealmAttribute.Host));
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho), new FurionRealmAttribute(FurionRealmAttribute.Self));

        convention.OnProvidersExecuting(CreateContext(controller));

        var realm = action.Selectors[0].EndpointMetadata.OfType<FurionRealmAttribute>().Single();
        await Assert.That(realm.Realms).IsEquivalentTo([FurionRealmAttribute.Self], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证动作未标注接受域时沿用控制器声明
    /// </summary>
    [Test]
    public async Task OnProvidersExecuting_RealmAttribute_ControllerAppliesToAction()
    {
        var convention = CreateConvention(new FurionOptions(), new FakeControllerPluginProvider("acme"));
        var controller = CreateController(typeof(FurionControllerFixture), new FurionControllerAttribute(), new FurionRealmAttribute(FurionRealmAttribute.Self));
        var action = CreateAction(controller, nameof(FurionControllerFixture.GetEcho));

        convention.OnProvidersExecuting(CreateContext(controller));

        var realm = action.Selectors[0].EndpointMetadata.OfType<FurionRealmAttribute>().Single();
        await Assert.That(realm.Realms).IsEquivalentTo([FurionRealmAttribute.Self], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 创建控制器模型
    /// </summary>
    /// <param name="type">控制器类型</param>
    /// <param name="attributes">模型特性</param>
    /// <returns>控制器模型</returns>
    private static ControllerModel CreateController(Type type, params object[] attributes)
    {
        var controller = new ControllerModel(type.GetTypeInfo(), [.. attributes]);
        controller.Selectors.Add(new SelectorModel());
        return controller;
    }

    /// <summary>
    /// 创建动作模型
    /// </summary>
    /// <param name="controller">控制器模型</param>
    /// <param name="methodName">方法名</param>
    /// <param name="attributes">模型特性</param>
    /// <returns>动作模型</returns>
    private static ActionModel CreateAction(ControllerModel controller, string methodName, params object[] attributes)
    {
        var method = controller.ControllerType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance)!;
        var action = new ActionModel(method, [.. attributes]) { ActionName = methodName };
        action.Selectors.Add(new SelectorModel());
        controller.Actions.Add(action);
        return action;
    }

    /// <summary>
    /// 创建提供器上下文
    /// </summary>
    /// <param name="controllers">控制器模型</param>
    /// <returns>提供器上下文</returns>
    private static ApplicationModelProviderContext CreateContext(params ControllerModel[] controllers)
    {
        var context = new ApplicationModelProviderContext(controllers.Select(static controller => controller.ControllerType));
        foreach (var controller in controllers)
        {
            context.Result.Controllers.Add(controller);
        }

        return context;
    }

    /// <summary>
    /// 创建应用模型
    /// </summary>
    /// <param name="controllers">控制器模型</param>
    /// <returns>应用模型</returns>
    private static ApplicationModel CreateModel(params ControllerModel[] controllers)
    {
        var model = new ApplicationModel();
        foreach (var controller in controllers)
        {
            model.Controllers.Add(controller);
        }

        return model;
    }

    /// <summary>
    /// 读取动作谓词
    /// </summary>
    /// <param name="action">动作模型</param>
    /// <returns>谓词</returns>
    private static string? ResolveVerb(ActionModel action) => action.Selectors[0].ActionConstraints.OfType<HttpMethodActionConstraint>().SingleOrDefault()?.HttpMethods.SingleOrDefault();

    /// <summary>
    /// 只收集警告的内存日志记录器
    /// </summary>
    /// <remarks>
    /// 仅把警告级别的消息追加到公开的 <c>Warnings</c> 列表。
    /// 供断言检查控制器约定输出了哪些警告。
    /// </remarks>
    private sealed class RecordingLogger : ILogger<FurionControllerConvention>
    {
        /// <summary>
        /// 已记录的警告文本
        /// </summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    /// <summary>
    /// 可控制何时放行的授权策略提供器
    /// </summary>
    /// <remarks>
    /// 每次取策略都返回同一个未完成的异步任务。
    /// 放行后返回一个非空策略。
    /// 供断言检查模型构建是否同步阻塞策略提供器。
    /// </remarks>
    private sealed class PendingPolicyProvider : IAuthorizationPolicyProvider
    {
        /// <summary>
        /// 取策略的等待任务
        /// </summary>
        private readonly TaskCompletionSource<AuthorizationPolicy?> _pending = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 取策略调用次数
        /// </summary>
        public int GetPolicyCalls { get; private set; }

        /// <summary>
        /// 放行等待中的取策略调用
        /// </summary>
        public void Release() => _pending.TrySetResult(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        /// <inheritdoc />
        public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            GetPolicyCalls++;
            return _pending.Task;
        }

        /// <inheritdoc />
        public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => Task.FromResult(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        /// <inheritdoc />
        public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => Task.FromResult<AuthorizationPolicy?>(null);
    }

    /// <summary>
    /// 固定给出插件归属与挂载槽位的假控制器提供方
    /// </summary>
    /// <remarks>
    /// 挂载槽位指插件对外暴露 HTTP 路由的固定位置与 URL 前缀。
    /// 构造时写死插件标识与槽位，按是否有标识决定返回成功。
    /// </remarks>
    private sealed class FakeControllerPluginProvider : IFurionControllerPluginProvider
    {
        /// <summary>
        /// 固定归属插件标识，空表示无归属
        /// </summary>
        private readonly string? _pluginId;

        /// <summary>
        /// 固定端点挂载槽位
        /// </summary>
        private readonly FurionPluginMountSlot _mount;

        /// <summary>
        /// 初始化测试用归属解析
        /// </summary>
        /// <param name="pluginId">固定归属插件标识，空表示无归属</param>
        /// <param name="mount">固定端点挂载槽位，缺省普通插件槽</param>
        public FakeControllerPluginProvider(string? pluginId, FurionPluginMountSlot mount = FurionPluginMountSlot.Plugin)
        {
            _pluginId = pluginId;
            _mount = mount;
        }

        /// <inheritdoc />
        public bool TryGetPluginId(Assembly assembly, out string? pluginId)
        {
            pluginId = _pluginId;
            return _pluginId is not null;
        }

        /// <inheritdoc />
        public bool TryGetPluginMount(Assembly assembly, out FurionPluginMountSlot mount)
        {
            mount = _mount;
            return _pluginId is not null;
        }
    }
}
