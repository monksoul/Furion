// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 检查控制器在框架内按 ASP.NET Core 原生管线提供路由、绑定与卸载行为
/// </summary>
/// <remarks>
/// 宿主只调用 AddFurion 与 UseFurion，不手工登记控制器。
/// 贴 FurionController 标记的类按原生管线提供路由与参数绑定。
/// 部件装载后路由即时可达，部件卸载后路由与动作描述符立即消失。
/// 描述符指框架记录每个动作信息的对象。
/// 残留指卸载后还留在路由表或描述符里的东西。
/// </remarks>
public sealed class FurionControllersIntegrationTests
{
    /// <summary>
    /// 验证宿主零装配下默认规则生成的路由与谓词可直连，未命中前缀且无默认谓词的动作按原生语义接受任意谓词
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DefaultRules_ServeRequestsWithoutHostWiring(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/GetEcho", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerFixture/GetEcho", cancellationToken)).IsEqualTo("echo");
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/FindAll", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/FetchOne", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/QueryOne", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerFixture/GetById?id=7", cancellationToken)).IsEqualTo("7");
            await Assert.That((await client.DeleteAsync(baseUrl + "/FurionControllerFixture/DeleteOne", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.DeleteAsync(baseUrl + "/FurionControllerFixture/RemoveOne", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.DeleteAsync(baseUrl + "/FurionControllerFixture/ClearAll", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.PatchAsync(baseUrl + "/FurionControllerFixture/PatchOne", null, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.PostAsJsonAsync(baseUrl + "/FurionControllerFixture/PostCreate", new FurionControllerPayload { Name = "created" }, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.PostAsJsonAsync(baseUrl + "/FurionControllerFixture/PostCreate", new FurionControllerPayload { Name = "created" }, cancellationToken)).Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("created");
            await Assert.That((await client.PutAsJsonAsync(baseUrl + "/FurionControllerFixture/PutUpdate", new FurionControllerPayload { Name = "updated" }, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await client.PostAsJsonAsync(baseUrl + "/FurionControllerFixture/Whatever", new FurionControllerPayload(), cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerFixture/Whatever", cancellationToken)).IsEqualTo("whatever");
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerFixture/Index", cancellationToken)).IsEqualTo("index");
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/PostCreate", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/GetMissing", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证宿主把控制器约定登记为独立选项并即时作用到路由，插件不得读取大脑选项包装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ControllerOptions_DriveRoutes_AndPluginCannotReadHostOptionsWrapper(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(options => options.Controllers.ControllerRouteTemplate = "api/[controller]", cancellationToken);
        try
        {
            var effective = app.Services.GetRequiredService<IOptions<FurionControllerOptions>>().Value;
            var snapshot = app.Services.GetRequiredService<IOptionsSnapshot<FurionControllerOptions>>().Value;
            var monitor = app.Services.GetRequiredService<IOptionsMonitor<FurionControllerOptions>>().CurrentValue;
            await Assert.That(effective.ControllerRouteTemplate).IsEqualTo("api/[controller]");
            await Assert.That(snapshot.ControllerRouteTemplate).IsEqualTo("api/[controller]");
            await Assert.That(monitor.ControllerRouteTemplate).IsEqualTo("api/[controller]");

            var registry = app.Services.GetRequiredService<FurionDynamicServiceRegistry>();
            var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), app.Services);
            var pluginOptions = view.GetService(typeof(IOptions<FurionControllerOptions>)) as IOptions<FurionControllerOptions>;
            await Assert.That(pluginOptions).IsNull().Because("Plugins must not read the brain options wrapper.");

            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/api/FurionControllerFixture/GetEcho", cancellationToken)).IsEqualTo("echo");
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/GetEcho", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证非公开实例方法、静态方法与 [NonAction] 公开方法不成为端点，与原生控制器发现规则一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NonPublicStaticAndNonActionMethods_DoNotBecomeEndpoints(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            var actionNames = GetDescriptors(app)
                .Where(static descriptor => descriptor.ControllerTypeInfo.AsType() == typeof(FurionControllerVisibilityFixture))
                .Select(static descriptor => descriptor.ActionName)
                .ToList();

            await Assert.That(actionNames).IsEquivalentTo(["GetVisible"], CollectionOrdering.Matching);

            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerVisibilityFixture/GetVisible", cancellationToken)).IsEqualTo("visible");
            foreach (var path in new[] { "GetIgnored", "GetPrivate", "GetProtected", "GetInternal", "GetStatic" })
            {
                await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerVisibilityFixture/" + path, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            }
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证按方法名前缀推断的 HEAD 与 OPTIONS 动作经原生管线可达
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InferredHeadAndOptionsActions_AreReachable(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, baseUrl + "/FurionControllerFixture/HeadMeta"), cancellationToken);
            await Assert.That(head.StatusCode).IsEqualTo(HttpStatusCode.OK);

            using var options = await client.SendAsync(new HttpRequestMessage(HttpMethod.Options, baseUrl + "/FurionControllerFixture/OptionsAll"), cancellationToken);
            await Assert.That(options.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await options.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("options");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证标记控制器继承普通基类时基类公开方法成为动作、基类 [NonAction] 与 object 方法不暴露，与原生发现规则一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InheritedActions_FollowNativeDiscovery(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            var actionNames = GetDescriptors(app)
                .Where(static descriptor => descriptor.ControllerTypeInfo.AsType() == typeof(FurionControllerDerivedFixture))
                .Select(static descriptor => descriptor.ActionName)
                .ToList();

            await Assert.That(actionNames).Contains("GetFromBase");
            await Assert.That(actionNames).Contains("GetFromDerived");
            await Assert.That(actionNames).DoesNotContain("GetIgnoredBase");
            await Assert.That(actionNames).DoesNotContain("ToString");

            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerDerivedFixture/GetFromBase", cancellationToken)).IsEqualTo("base");
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerDerivedFixture/GetFromDerived", cancellationToken)).IsEqualTo("derived");
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerDerivedFixture/GetIgnoredBase", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证显式特性与标记命名完全按原生语义生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExplicitAttributesAndMarkerName_FollowNativeSemantics(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/furion-fixture-explicit/11", cancellationToken)).IsEqualTo("11");
            await Assert.That(await client.GetStringAsync(baseUrl + "/furion-fixture-explicit/Bare", cancellationToken)).IsEqualTo("bare");
            await Assert.That((await client.PostAsJsonAsync(baseUrl + "/furion-fixture-explicit/submit", new FurionControllerPayload { Name = "submitted" }, cancellationToken)).Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("submitted");
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionRenamedFixture/GetRenamed", cancellationToken)).IsEqualTo("renamed");
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerApiControllerFixture/GetExplicit", cancellationToken)).IsEqualTo("explicit");
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerExcludedFixture/GetExcluded", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerUnmarkedFixture/GetUnmarked", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证类名尾缀剥离生成路由段且类名与控制器元数据分毫不动
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RouteSuffixes_StripRouteSegmentOnly(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionSuffixUser/GetProfile", cancellationToken)).IsEqualTo("profile");
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionSuffixOrder/GetOrders", cancellationToken)).IsEqualTo("orders");
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionSuffixClassic/GetClassic", cancellationToken)).IsEqualTo("suffix-classic");
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionSuffixCaseSERVICE/GetCased", cancellationToken)).IsEqualTo("cased");
            await Assert.That(await client.GetStringAsync(baseUrl + "/furion-route-explicit/GetRouted", cancellationToken)).IsEqualTo("routed");
            await Assert.That((await client.GetAsync(baseUrl + "/FurionSuffixUserService/GetProfile", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);

            var descriptors = GetDescriptors(app);
            var descriptor = GetDescriptor(descriptors, typeof(FurionSuffixUserService), nameof(FurionSuffixUserService.GetProfile));
            await Assert.That(descriptor.ControllerName).IsEqualTo("FurionSuffixUserService");
            await Assert.That(descriptor.AttributeRouteInfo!.Template).IsEqualTo("FurionSuffixUser/GetProfile");
            await Assert.That(descriptor.RouteValues["controller"]).IsEqualTo("FurionSuffixUserService");
            await Assert.That(descriptor.ControllerTypeInfo.AsType()).IsEqualTo(typeof(FurionSuffixUserService));
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证纯尾缀类名不生成空段而按确定性规则
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EmptyRouteSegment_FallsBackToDeterministicName(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/ServicesController/GetFallback", cancellationToken)).IsEqualTo("fallback");
            await Assert.That(await client.GetStringAsync(baseUrl + "/Order/GetOrder", cancellationToken)).IsEqualTo("order");

            var descriptor = GetDescriptor(GetDescriptors(app), typeof(ServicesController), nameof(ServicesController.GetFallback));
            await Assert.That(descriptor.AttributeRouteInfo!.Template).IsEqualTo("ServicesController/GetFallback");
            await Assert.That(descriptor.ControllerName).IsEqualTo("Services");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证 ApiController 语义带来自动 400
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApiControllerSemantics_ReturnAutomaticBadRequest(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            var response = await client.PostAsJsonAsync(baseUrl + "/FurionControllerFixture/PostValidated", new { count = 3 }, cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
            await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("application/problem+json");
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(body).Contains("Name");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证筛选器在自动生成的端点上照常执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Filters_ExecuteOnGeneratedEndpoints(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            var response = await client.GetAsync(baseUrl + "/FurionControllerFilterFixture/GetFiltered", cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(response.Headers.GetValues("x-furion-fixture-filter").Single()).IsEqualTo("on");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证绑定源推断与显式覆盖逐项对齐原生
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BindingSources_FollowNativeInference(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            var descriptors = GetDescriptors(app);
            await Assert.That(GetBindingSource(descriptors, typeof(FurionControllerFixture), nameof(FurionControllerFixture.PostCreate), "payload")).IsEqualTo(BindingSource.Body);
            await Assert.That(GetBindingSource(descriptors, typeof(FurionControllerFixture), nameof(FurionControllerFixture.GetById), "id")).IsEqualTo(BindingSource.Query);
            await Assert.That(GetBindingSource(descriptors, typeof(FurionControllerFixture), nameof(FurionControllerFixture.GetQuery), "payload")).IsEqualTo(BindingSource.Query);
            await Assert.That(GetBindingSource(descriptors, typeof(FurionControllerFixture), nameof(FurionControllerFixture.PostBody), "payload")).IsEqualTo(BindingSource.Body);
            await Assert.That(GetBindingSource(descriptors, typeof(FurionControllerExplicitFixture), nameof(FurionControllerExplicitFixture.GetDetail), "id")).IsEqualTo(BindingSource.Path);

            var action = GetDescriptor(descriptors, typeof(FurionControllerFixture), nameof(FurionControllerFixture.GetEcho));
            await Assert.That(action.AttributeRouteInfo!.Template).IsEqualTo("FurionControllerFixture/GetEcho");
            await Assert.That(action.FilterDescriptors).Contains(static descriptor => descriptor.Filter.GetType().Name.StartsWith("ModelStateInvalidFilter", StringComparison.Ordinal));
            await Assert.That(app.Services.GetRequiredService<IActionDescriptorChangeProvider>()).IsNotNull();

            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerFixture/GetQuery?Name=query-name", cancellationToken)).IsEqualTo("query-name");
            await Assert.That((await client.PostAsJsonAsync(baseUrl + "/FurionControllerFixture/PostBody", new FurionControllerPayload { Name = "body-name" }, cancellationToken)).Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("body-name");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证 ApiExplorer 可见性
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApiExplorer_ListsGeneratedEndpoints(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            await Assert.That(await client.GetStringAsync(baseUrl + "/FurionControllerFixture/GetEcho", cancellationToken)).IsEqualTo("echo");

            var descriptions = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items.SelectMany(static group => group.Items).ToList();
            var description = descriptions.Single(static item => (item.ActionDescriptor as ControllerActionDescriptor)?.ActionName == nameof(FurionControllerFixture.GetEcho));
            await Assert.That(description.RelativePath).IsEqualTo("FurionControllerFixture/GetEcho");
            await Assert.That(description.HttpMethod).IsEqualTo("GET");
            await Assert.That(descriptions).Contains(static item => (item.ActionDescriptor as ControllerActionDescriptor)?.ActionName == nameof(FurionControllerFixture.DeleteOne) && item.HttpMethod == "DELETE");
            await Assert.That(descriptions).DoesNotContain(static item => (item.ActionDescriptor as ControllerActionDescriptor)?.ControllerName == "FurionControllerExcludedFixture");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证热拔插装载即路由可达、卸载即描述符与路由零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HotPlug_AddRemoveParts_TogglesRouteAndDescriptors(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            var url = baseUrl + "/FurionControllerFixture/GetEcho";
            await Assert.That((await client.GetAsync(url, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);

            FurionApplicationParts.Add(app.Services, typeof(FurionControllerFixture).Assembly);
            await Assert.That((await client.GetAsync(url, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);

            FurionApplicationParts.Remove(app.Services, typeof(FurionControllerFixture).Assembly);

            await Assert.That((await client.GetAsync(url, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            await Assert.That(GetDescriptors(app)).DoesNotContain(static descriptor => descriptor.ControllerTypeInfo.AsType() == typeof(FurionControllerFixture));

            FurionApplicationParts.Add(app.Services, typeof(FurionControllerFixture).Assembly);

            await Assert.That((await client.GetAsync(url, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(GetDescriptors(app)).Contains(static descriptor => descriptor.ControllerTypeInfo.AsType() == typeof(FurionControllerFixture));
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证未认领的程序集部件不能被摘除
    /// </summary>
    /// <remarks>
    /// 未认领的部件不属于这个程序集，摘除请求不生效。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Remove_AssemblyNeverClaimed_KeepsHostParts(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            using var client = new HttpClient();
            var url = baseUrl + "/FurionControllerFixture/GetEcho";

            FurionApplicationParts.Remove(app.Services, typeof(FurionControllerFixture).Assembly);

            await Assert.That((await client.GetAsync(url, cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(GetDescriptors(app)).Contains(static descriptor => descriptor.ControllerTypeInfo.AsType() == typeof(FurionControllerFixture));
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证程序集简单名相同的另一个程序集实例不被连带摘除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Remove_SameSimpleNameOtherInstance_KeepsHostParts(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        try
        {
            var host = typeof(FurionControllerFixture).Assembly;
            var twin = Assembly.Load(await File.ReadAllBytesAsync(host.Location, cancellationToken));
            await Assert.That(twin.GetName().Name).IsEqualTo(host.GetName().Name);
            await Assert.That(twin).IsNotSameReferenceAs(host);

            FurionApplicationParts.Add(app.Services, twin);
            FurionApplicationParts.Remove(app.Services, twin);

            using var client = new HttpClient();
            await Assert.That((await client.GetAsync(baseUrl + "/FurionControllerFixture/GetEcho", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(GetDescriptors(app)).Contains(static descriptor => descriptor.ControllerTypeInfo.AsType() == typeof(FurionControllerFixture));
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证真实插件控制器获得插件前缀、绝对路由不逃逸且请求可达、移除部件后零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginController_RealPluginLoadContext_GetsPrefixedAndRemoves(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        var directory = TestHelpers.CreateTempDirectory();
        AssemblyLoadContext? loadContext = null;
        Assembly? assembly = null;
        try
        {
            (assembly, loadContext) = InstallPrefixedPlugin(app, directory);

            using (var client = new HttpClient())
            {
                await Assert.That(await TestWait.ForBodyAsync(client, baseUrl + "/furion/route-token/Token/echo", "token-ok", cancellationToken: cancellationToken)).IsEqualTo("token-ok");
                await Assert.That(await TestWait.ForBodyAsync(client, baseUrl + "/furion/route-token/root-escape", "escaped-ok", cancellationToken: cancellationToken)).IsEqualTo("escaped-ok");
            }

            var tokenActions = GetDescriptors(app).Where(static descriptor => descriptor.ControllerName == "Token").ToList();
            var echo = tokenActions.Single(descriptor => descriptor.ActionName == "Echo").AttributeRouteInfo!.Template!;
            var escape = tokenActions.Single(descriptor => descriptor.ActionName == "Escape").AttributeRouteInfo!.Template!;

            await Assert.That(echo.TrimStart('/')).IsEqualTo("furion/route-token/Token/echo");
            await Assert.That(escape.TrimStart('/')).IsEqualTo("furion/route-token/root-escape");
            await Assert.That(tokenActions).All(descriptor => descriptor.EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Single().PluginId == "route-token");

            FurionApplicationParts.Remove(app.Services, assembly);

            await Assert.That(GetDescriptors(app)).DoesNotContain(static descriptor => descriptor.ControllerName == "Token");
        }
        finally
        {
            loadContext?.Unload();
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证插件控制器异步与同步动作挂死都按同一限时回写 504，宿主控制器动作不受插件调用限时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginAction_Hangs_ReturnsGatewayTimeout_AndHostActionIsNotTimedOut(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        Assembly? assembly = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
            builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
            builder.AddFurion(options => options.PluginCall.InvocationTimeout = TimeSpan.FromMilliseconds(400));
            app = builder.Build();
            app.UseFurion();
            (assembly, loadContext) = InstallHangPlugin(app, directory);
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            var baseUrl = app.Urls.First();

            using var client = new HttpClient();
            await TestWait.ForBodyAsync(client, baseUrl + "/furion/hang-token/Hang/ready", "ready", cancellationToken: cancellationToken);

            var stopwatch = Stopwatch.StartNew();
            using var hung = await client.GetAsync(baseUrl + "/furion/hang-token/Hang/hang", cancellationToken);
            stopwatch.Stop();

            await Assert.That(hung.StatusCode).IsEqualTo(HttpStatusCode.GatewayTimeout);
            var body = await hung.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(body).Contains("Plugin handler timed out");
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(15)).IsTrue().Because($"Hung plugin action was not bounded, elapsed {stopwatch.Elapsed}.");

            var syncStopwatch = Stopwatch.StartNew();
            using var syncHung = await client.GetAsync(baseUrl + "/furion/hang-token/Hang/sync-hang", cancellationToken);
            syncStopwatch.Stop();
            await Assert.That(syncHung.StatusCode).IsEqualTo(HttpStatusCode.GatewayTimeout);
            await Assert.That(syncStopwatch.Elapsed < TimeSpan.FromSeconds(15)).IsTrue().Because($"Hung synchronous plugin action was not bounded, elapsed {syncStopwatch.Elapsed}.");

            using var slow = await client.GetAsync(baseUrl + "/FurionControllerFixture/GetSlow", cancellationToken);
            await Assert.That(slow.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await slow.Content.ReadAsStringAsync(cancellationToken)).DoesNotContain("Plugin handler timed out");
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 编译并装载含永不返回动作的插件控制器
    /// </summary>
    /// <param name="app">宿主应用</param>
    /// <param name="directory">插件安装目录</param>
    /// <returns>插件程序集与其装载上下文</returns>
    private static (Assembly Assembly, AssemblyLoadContext LoadContext) InstallHangPlugin(WebApplication app, string directory)
    {
        Directory.CreateDirectory(Path.Combine(directory, "snippets"));
        File.WriteAllText(Path.Combine(directory, "snippets", "HangController.cs"), """
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Furion.Mvc;

namespace HangTokenPlugin;

[FurionController]
/// <summary>
/// 挂起控制器
/// </summary>
/// <remarks>
/// 提供就绪、异步挂起与同步挂起三个端点，供看门狗与停机用例驱动。
/// </remarks>
[AllowAnonymous]
public sealed class HangController
{
    /// <summary>
    /// 就绪端点
    /// </summary>
    /// <returns>固定文本</returns>
    [HttpGet("ready")]
    public string Ready() => "ready";

    /// <summary>
    /// 异步挂起端点
    /// </summary>
    /// <returns>永不完成的任务</returns>
    [HttpGet("hang")]
    public async Task<string> Hang()
    {
        await Task.Delay(Timeout.InfiniteTimeSpan);
        return "never";
    }

    /// <summary>
    /// 同步挂起端点
    /// </summary>
    /// <returns>永不返回</returns>
    [HttpGet("sync-hang")]
    public string SyncHang()
    {
        Thread.Sleep(5_000);
        return "never";
    }
}
""");
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
        var entry = FurionTestPluginCompiler.Compile(directory, "hang-token", ["snippets/**"]);
        var assemblyPath = Path.Combine(directory, entry);
        var context = new FurionPluginLoadContext("hang-token", assemblyPath);
        var assembly = context.LoadFromAssemblyPath(assemblyPath);
        FurionApplicationParts.Add(app.Services, assembly);
        return (assembly, context);
    }

    /// <summary>
    /// 验证无标记、继承 Controller 的插件控制器，约定动作装载即路由可达
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UnmarkedConventionalController_IsReachableAfterLoad(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        var directory = Path.Combine(Path.GetTempPath(), "furion-plain-" + Guid.NewGuid().ToString("N"));
        AssemblyLoadContext? loadContext = null;
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "PlainController.cs"), """
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PlainTokenPlugin;

[AllowAnonymous]
public sealed class PlainController : Controller
{
    [HttpGet]
    public IActionResult Index() => Content("plain-index");
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
            var entry = FurionTestPluginCompiler.Compile(directory, "plain-token", ["snippets/**"]);
            var assemblyPath = Path.Combine(directory, entry);
            var context = new FurionPluginLoadContext("plain-token", assemblyPath);
            loadContext = context;
            var assembly = context.LoadFromAssemblyPath(assemblyPath);
            FurionApplicationParts.Add(app.Services, assembly);

            var found = GetDescriptors(app)
                .Where(descriptor => descriptor.ControllerTypeInfo.Assembly == assembly)
                .Select(static descriptor => $"{descriptor.ControllerName}/{descriptor.ActionName} tpl={descriptor.AttributeRouteInfo?.Template ?? "<null>"}")
                .ToList();

            using var client = new HttpClient();
            using var response = await client.GetAsync(baseUrl + "/furion/plain-token/Plain/Index", cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK).Because($"status={response.StatusCode} body={body}; descriptors=[{string.Join(" | ", found)}]");
            await Assert.That(body).IsEqualTo("plain-index");
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 编译并在独立插件装载上下文中装载控制器
    /// </summary>
    /// <param name="app">宿主应用</param>
    /// <param name="directory">插件安装目录</param>
    /// <returns>插件程序集与其装载上下文</returns>
    private static (Assembly Assembly, AssemblyLoadContext LoadContext) InstallPrefixedPlugin(WebApplication app, string directory)
    {
        Directory.CreateDirectory(Path.Combine(directory, "snippets"));
        File.WriteAllText(Path.Combine(directory, "snippets", "TokenController.cs"), """
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Furion.Mvc;

namespace RouteTokenPlugin;

[FurionController]
[AllowAnonymous]
public sealed class TokenController
{
    [HttpGet("echo")]
    public string Echo() => "token-ok";

    [HttpGet("/root-escape")]
    public string Escape() => "escaped-ok";
}
""");
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
        var entry = FurionTestPluginCompiler.Compile(directory, "route-token", ["snippets/**"]);
        var assemblyPath = Path.Combine(directory, entry);
        var context = new FurionPluginLoadContext("route-token", assemblyPath);
        var assembly = context.LoadFromAssemblyPath(assemblyPath);
        FurionApplicationParts.Add(app.Services, assembly);
        return (assembly, context);
    }

    /// <summary>
    /// 启动仅经 AddFurion 与 UseFurion 装配的真实宿主
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用与基地址</returns>
    private static Task<(WebApplication App, string BaseUrl)> StartAppAsync(CancellationToken cancellationToken) => StartAppAsync(null, cancellationToken);

    /// <summary>
    /// 启动仅经 AddFurion 与 UseFurion 装配的真实宿主
    /// </summary>
    /// <param name="configure">大脑配置回调，空时不额外配置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用与基地址</returns>
    private static async Task<(WebApplication App, string BaseUrl)> StartAppAsync(Action<FurionOptions>? configure, CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion(configure);
        var app = builder.Build();
        app.UseFurion();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return (app, app.Urls.First());
    }

    /// <summary>
    /// 读取控制器操作描述集合
    /// </summary>
    /// <param name="app">宿主应用</param>
    /// <returns>控制器操作描述集合</returns>
    private static List<ControllerActionDescriptor> GetDescriptors(WebApplication app) => [.. app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>()];

    /// <summary>
    /// 读取指定动作的操作描述
    /// </summary>
    /// <param name="descriptors">控制器操作描述集合</param>
    /// <param name="controllerType">控制器类型</param>
    /// <param name="actionName">动作名</param>
    /// <returns>操作描述</returns>
    private static ControllerActionDescriptor GetDescriptor(List<ControllerActionDescriptor> descriptors, Type controllerType, string actionName) => descriptors.Single(descriptor => descriptor.ControllerTypeInfo.AsType() == controllerType && descriptor.ActionName == actionName);

    /// <summary>
    /// 读取指定参数的绑定源
    /// </summary>
    /// <param name="descriptors">控制器操作描述集合</param>
    /// <param name="controllerType">控制器类型</param>
    /// <param name="actionName">动作名</param>
    /// <param name="parameterName">参数名</param>
    /// <returns>绑定源</returns>
    private static BindingSource? GetBindingSource(List<ControllerActionDescriptor> descriptors, Type controllerType, string actionName, string parameterName) => GetDescriptor(descriptors, controllerType, actionName).Parameters.Single(parameter => parameter.Name == parameterName).BindingInfo!.BindingSource;
}
