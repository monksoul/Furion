// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 验证插件动态端点数据源的单元测试
/// </summary>
/// <remarks>
/// 根槽端点直接挂宿主根，同方法同模板必须启动期失败，不允许静默覆盖。
/// 普通插件槽的同模板端点按插件隔离。
/// </remarks>
public sealed class FurionPluginEndpointDataSourceTests
{
    /// <summary>
    /// 验证路由模板归一折叠斜杠、去尾斜杠并转小写
    /// </summary>
    [Test]
    public async Task RouteTemplateNormalizer_CollapsesDuplicateSlashes()
    {
        await Assert.That(FurionRouteTemplateNormalizer.Normalize("//A//b/")).IsEqualTo("a/b");
        await Assert.That(FurionRouteTemplateNormalizer.Normalize("/a//{*path}/")).IsEqualTo("a/{*}");
    }

    /// <summary>
    /// 验证两个根槽插件注册同方法同模板时失败
    /// </summary>
    [Test]
    public async Task Add_RootSlotDuplicateRoute_Throws()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.Add(Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-a"));

        var exception = (await Assert.That(() => source.Add(Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-b"))).ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Message).Contains("host root");
    }

    /// <summary>
    /// 验证根槽端点占用平台保留前缀时登记失败
    /// </summary>
    [Test]
    public async Task RootSlot_EndpointUnderReservedPrefix_IsRejected()
    {
        using var source = new FurionPluginEndpointDataSource();

        await Assert.That(() => source.Add(Endpoint("/furion/health", "GET", FurionPluginMountSlot.Root, "site-a")))
            .ThrowsExactly<FurionPluginRouteMappingException>();
        await Assert.That(() => source.Add(Endpoint("/api/status", "GET", FurionPluginMountSlot.Root, "site-a")))
            .ThrowsExactly<FurionPluginRouteMappingException>();
    }

    /// <summary>
    /// 验证接口前缀在根槽端点与根进程代理之间口径一致
    /// </summary>
    [Test]
    public async Task RootSlot_ApiPath_MatchesInProcessRootBehavior()
    {
        using var source = new FurionPluginEndpointDataSource();

        await Assert.That(FurionReservedPathPolicy.IsPlatformPath("/api/status", FurionDefaults.RoutePrefix)).IsTrue();
        await Assert.That(() => source.Add(Endpoint("/api/status", "GET", FurionPluginMountSlot.Root, "site-a")))
            .ThrowsExactly<FurionPluginRouteMappingException>();
        await Assert.That(() => source.Add(Endpoint("/status", "GET", FurionPluginMountSlot.Root, "site-a")))
            .IsNull();
    }

    /// <summary>
    /// 验证根槽唯一性按规范化模板判定
    /// </summary>
    /// <remarks>
    /// <c>about</c>、<c>/about</c> 与 <c>/about/</c> 是同一条路由。
    /// </remarks>
    [Test]
    public async Task Add_RootSlotEquivalentRoutes_Throws()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.Add(Endpoint("about", "GET", FurionPluginMountSlot.Root, "site-a"));

        await Assert.That(() => source.Add(Endpoint("/about", "GET", FurionPluginMountSlot.Root, "site-a"))).ThrowsExactly<FurionPluginRouteMappingException>();
        await Assert.That(() => source.Add(Endpoint("/about/", "GET", FurionPluginMountSlot.Root, "site-a"))).ThrowsExactly<FurionPluginRouteMappingException>();
    }

    /// <summary>
    /// 验证端点声明宿主侧不存在的授权策略时在登记期失败
    /// </summary>
    /// <remarks>
    /// 插件自有策略在宿主授权中间件里取不到，运行期返回 500。
    /// </remarks>
    [Test]
    public async Task Add_UnknownAuthorizationPolicy_Throws()
    {
        using var source = new FurionPluginEndpointDataSource(Options.Create(new AuthorizationOptions()));

        var exception = (await Assert.That(() =>
            source.Add(Endpoint("/guarded", "GET", FurionPluginMountSlot.Plugin, "acme", new AuthorizeAttribute { Policy = "Orders.Read" }))).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Message).Contains("Orders.Read");
        await Assert.That(source.Endpoints).IsEmpty();
    }

    /// <summary>
    /// 验证宿主侧已注册的授权策略放行
    /// </summary>
    [Test]
    public async Task Add_KnownAuthorizationPolicy_Succeeds()
    {
        var options = new AuthorizationOptions();
        options.AddPolicy("Orders.Read", static policy => policy.RequireAuthenticatedUser());
        using var source = new FurionPluginEndpointDataSource(Options.Create(options));

        source.Add(Endpoint("/guarded", "GET", FurionPluginMountSlot.Plugin, "acme", new AuthorizeAttribute { Policy = "Orders.Read" }));

        await Assert.That(source.Endpoints).HasSingleItem();
    }

    /// <summary>
    /// 验证插件端点携带原生请求限时元数据
    /// </summary>
    [Test]
    public async Task Add_WithBrainOptions_DisablesNativeTimeout()
    {
        using var source = new FurionPluginEndpointDataSource(options: Options.Create(new FurionOptions()));

        source.Add(Endpoint("/timed", "GET", FurionPluginMountSlot.Plugin, "acme"));

        var endpoint = (await Assert.That(source.Endpoints).HasSingleItem())!;
        await Assert.That(endpoint.Metadata.GetMetadata<RequestTimeoutPolicy>()).IsNull();
        await Assert.That(endpoint.Metadata.GetMetadata<DisableRequestTimeoutAttribute>()).IsNotNull();
    }

    /// <summary>
    /// 验证插件声明的负数调用限时被登记期拒绝
    /// </summary>
    /// <param name="timeoutSeconds">声明的限时秒数</param>
    [Test]
    [Arguments(-1)]
    [Arguments(-100)]
    public async Task TimeoutSeconds_Negative_EndpointRegistrationRejected(int timeoutSeconds)
    {
        using var source = new FurionPluginEndpointDataSource(options: Options.Create(new FurionOptions()));

        var exception = (await Assert.That(() => source.Add(Endpoint(
                "/timed",
                "GET",
                FurionPluginMountSlot.Plugin,
                "acme",
                new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = timeoutSeconds })))
            .ThrowsExactly<FurionPluginEndpointTimeoutException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginEndpointInvalidRequestCode);
        await Assert.That(source.Endpoints).IsEmpty();
    }

    /// <summary>
    /// 验证限时秒数为零时按未声明登记
    /// </summary>
    [Test]
    public async Task TimeoutSeconds_Zero_IsRegisteredAsUndeclared()
    {
        using var source = new FurionPluginEndpointDataSource(options: Options.Create(new FurionOptions()));

        source.Add(Endpoint("/timed", "GET", FurionPluginMountSlot.Plugin, "acme", new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = 0 }));

        await Assert.That(source.Endpoints).HasSingleItem();
    }

    /// <summary>
    /// 验证超过上限的调用限时被登记期拒绝
    /// </summary>
    [Test]
    public async Task TimeoutSeconds_MaxValue_EndpointRegistrationRejected()
    {
        using var source = new FurionPluginEndpointDataSource(options: Options.Create(new FurionOptions()));

        var exception = (await Assert.That(() => source.Add(Endpoint(
                "/timed",
                "GET",
                FurionPluginMountSlot.Plugin,
                "acme",
                new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = int.MaxValue })))
            .ThrowsExactly<FurionPluginEndpointTimeoutException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginEndpointInvalidRequestCode);
    }

    /// <summary>
    /// 验证插件声明关闭调用限时被登记期拒绝
    /// </summary>
    [Test]
    public async Task DisableTimeout_DeclaredByPlugin_IsRejected()
    {
        using var source = new FurionPluginEndpointDataSource(options: Options.Create(new FurionOptions()));

        var exception = (await Assert.That(() => source.Add(Endpoint(
                "/stream",
                "GET",
                FurionPluginMountSlot.Plugin,
                "acme",
                new FurionPluginInvocationMetadataAttribute { DisableTimeout = true })))
            .ThrowsExactly<FurionPluginEndpointTimeoutException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginEndpointInvalidRequestCode);
    }

    /// <summary>
    /// 验证上限内的单次限时放宽照常登记
    /// </summary>
    [Test]
    public async Task TimeoutSeconds_WithinUpperBound_IsAcceptedWithoutNativePolicy()
    {
        var options = new FurionOptions();
        using var source = new FurionPluginEndpointDataSource(options: Options.Create(options));
        var declared = (int)options.PluginCall.InvocationTimeout.TotalSeconds * 2;

        source.Add(Endpoint("/timed", "GET", FurionPluginMountSlot.Plugin, "acme", new FurionPluginInvocationMetadataAttribute { TimeoutSeconds = declared }));

        var endpoint = (await Assert.That(source.Endpoints).HasSingleItem())!;
        await Assert.That(endpoint.Metadata.GetMetadata<RequestTimeoutPolicy>()).IsNull();
        await Assert.That(endpoint.Metadata.GetMetadata<DisableRequestTimeoutAttribute>()).IsNotNull();
        await Assert.That(endpoint.Metadata.GetMetadata<FurionPluginInvocationMetadataAttribute>()!.TimeoutSeconds).IsEqualTo(declared);
    }

    /// <summary>
    /// 验证空策略与大脑策略不参与校验
    /// </summary>
    [Test]
    public async Task Add_EmptyOrBrainPolicy_SkipsValidation()
    {
        using var source = new FurionPluginEndpointDataSource(Options.Create(new AuthorizationOptions()));

        source.Add(Endpoint("/open", "GET", FurionPluginMountSlot.Plugin, "acme", new AuthorizeAttribute()));
        source.Add(Endpoint("/brain", "GET", FurionPluginMountSlot.Plugin, "acme", new AuthorizeAttribute { Policy = FurionDefaults.FurionPolicyName }));

        await Assert.That(source.Endpoints).Count().IsEqualTo(2);
    }

    /// <summary>
    /// 验证根槽插件注册不同模板时成功
    /// </summary>
    [Test]
    public async Task Add_RootSlotDistinctRoutes_Succeeds()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.Add(Endpoint("/a", "GET", FurionPluginMountSlot.Root, "site-a"));
        source.Add(Endpoint("/b", "GET", FurionPluginMountSlot.Root, "site-a"));

        await Assert.That(source.Endpoints).Count().IsEqualTo(2);
    }

    /// <summary>
    /// 验证根槽的任意谓词端点与同模板 GET 端点冲突
    /// </summary>
    [Test]
    public async Task Add_RootSlotMethodlessThenGet_Throws()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.Add(Endpoint("/", null, FurionPluginMountSlot.Root, "site-a"));

        await Assert.That(() => source.Add(Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-b"))).ThrowsExactly<FurionPluginRouteMappingException>();
    }

    /// <summary>
    /// 验证根槽的 GET 端点与同模板任意谓词端点冲突
    /// </summary>
    [Test]
    public async Task Add_RootSlotGetThenMethodless_Throws()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.Add(Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-a"));

        await Assert.That(() => source.Add(Endpoint("/", null, FurionPluginMountSlot.Root, "site-b"))).ThrowsExactly<FurionPluginRouteMappingException>();
    }

    /// <summary>
    /// 验证普通插件槽同模板互不冲突
    /// </summary>
    [Test]
    public async Task Add_PluginSlotSameRoute_IsIsolated()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.Add(Endpoint("/furion/acme/ping", "GET", FurionPluginMountSlot.Plugin, "acme"));
        source.Add(Endpoint("/furion/acme/ping", "GET", FurionPluginMountSlot.Plugin, "acme"));

        await Assert.That(source.Endpoints).Count().IsEqualTo(2);
    }

    /// <summary>
    /// 验证移除根槽端点后同路由可以重新登记
    /// </summary>
    [Test]
    public async Task Remove_RootSlot_AllowsReAdd()
    {
        using var source = new FurionPluginEndpointDataSource();
        var endpoint = Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-a");
        source.Add(endpoint);

        await Assert.That(source.Remove(endpoint)).IsTrue();
        source.Add(Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-b"));

        await Assert.That(source.Endpoints).HasSingleItem();
    }

    /// <summary>
    /// 验证按插件移除根槽端点后同路由可以重新登记
    /// </summary>
    [Test]
    public async Task RemovePlugin_RootSlot_AllowsOtherPlugin()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.Add(Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-a"));

        await Assert.That(source.RemovePlugin("site-a")).IsTrue();
        source.Add(Endpoint("/", "GET", FurionPluginMountSlot.Root, "site-b"));

        await Assert.That(source.Endpoints).HasSingleItem();
    }

    /// <summary>
    /// 验证根槽端点与宿主控制器或最小 API 同方法同模板时失败
    /// </summary>
    [Test]
    public async Task Add_RootSlotConflictsWithHostEndpoint_Throws()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.AttachHostDataSources([new HostEndpointDataSource(HostEndpoint("/site", "GET"))]);

        var exception = (await Assert.That(() => source.Add(Endpoint("/site", "GET", FurionPluginMountSlot.Root, "site-a"))).ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Code).IsEqualTo("route.mapping_conflict");
    }

    /// <summary>
    /// 验证参数名不同但形状相同的根槽端点同样与宿主端点冲突
    /// </summary>
    [Test]
    public async Task Add_RootSlotParameterShapeConflictsWithHostEndpoint_Throws()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.AttachHostDataSources([new HostEndpointDataSource(HostEndpoint("/site/{id}", "GET"))]);

        await Assert.That(() => source.Add(Endpoint("/site/{name}", "GET", FurionPluginMountSlot.Root, "site-a"))).ThrowsExactly<FurionPluginRouteMappingException>();
    }

    /// <summary>
    /// 验证根槽插件端点与宿主端点不冲突时允许登记
    /// </summary>
    /// <param name="template">插件端点模板</param>
    /// <param name="method">插件端点方法</param>
    [Test]
    [Arguments("/site", "POST")]
    [Arguments("/portal", "GET")]
    public async Task Add_RootSlotNonConflictingEndpoint_Succeeds(string template, string method)
    {
        using var source = new FurionPluginEndpointDataSource();
        source.AttachHostDataSources([new HostEndpointDataSource(HostEndpoint("/site", "GET"))]);

        source.Add(Endpoint(template, method, FurionPluginMountSlot.Root, "site-a"));

        await Assert.That(source.Endpoints).HasSingleItem();
    }

    /// <summary>
    /// 验证匿名与权限同时声明时匿名优先并保留两条声明
    /// </summary>
    [Test]
    public async Task Normalize_AllowAnonymousWithPermission_AnonymousWinsAndKeepsDeclarations()
    {
        var metadata = new List<object>
        {
            new AllowAnonymousAttribute(),
            new FurionPermissionAttribute("users.view")
        };

        var (permission, anonymous) = FurionPluginEndpointAuthorization.Normalize(metadata, "demo");

        await Assert.That(anonymous).IsTrue();
        await Assert.That(permission).IsNull();
        await Assert.That(metadata).Contains(static item => item is IAllowAnonymous);
        await Assert.That(metadata).Contains(static item => item is FurionPermissionAttribute);
        await Assert.That(metadata).DoesNotContain(static item => item is AuthorizeAttribute && item is not FurionPermissionAttribute)
            .Because("an anonymous declaration must not gain a synthesized Furion policy.");
    }

    /// <summary>
    /// 验证替换端点时仍执行根槽冲突检查且失败后保留原端点
    /// </summary>
    [Test]
    public async Task Replace_RootSlotConflict_ThrowsAndKeepsPrevious()
    {
        using var source = new FurionPluginEndpointDataSource();
        var previous = Endpoint("/a", "GET", FurionPluginMountSlot.Root, "site-a");
        var other = Endpoint("/b", "GET", FurionPluginMountSlot.Root, "site-b");
        source.Add(previous);
        source.Add(other);

        await Assert.That(() =>
            source.Replace(previous, Endpoint("/b", "GET", FurionPluginMountSlot.Root, "site-a"))).ThrowsExactly<FurionPluginRouteMappingException>();

        await Assert.That(source.Endpoints).Contains(previous);
        await Assert.That(source.Endpoints).Contains(other);
    }

    /// <summary>
    /// 验证管理槽端点与大脑认证端点同路由时失败
    /// </summary>
    [Test]
    public async Task Add_AdminSlotConflictsWithBrainEndpoint_Throws()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.AttachHostDataSources([new HostEndpointDataSource(HostEndpoint("/furion/auth/acme/challenge", "GET"))]);

        var exception = (await Assert.That(() =>
            source.Add(Endpoint("/furion/auth/acme/challenge", "GET", FurionPluginMountSlot.Admin, "console"))).ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Code).IsEqualTo("route.mapping_conflict");
    }

    /// <summary>
    /// 验证普通插件槽与宿主同路由互不干扰
    /// </summary>
    [Test]
    public async Task Add_PluginSlotSameAsHostRoute_IsIsolated()
    {
        using var source = new FurionPluginEndpointDataSource();
        source.AttachHostDataSources([new HostEndpointDataSource(HostEndpoint("/furion/acme/ping", "GET"))]);

        source.Add(Endpoint("/furion/acme/ping", "GET", FurionPluginMountSlot.Plugin, "acme"));

        await Assert.That(source.Endpoints).HasSingleItem();
    }

    /// <summary>
    /// 验证真实宿主装配后宿主端点数据源已挂到插件数据源并参与查重
    /// </summary>
    [Test]
    public async Task HostApplication_AttachesDataSourcesAndDetectsConflict()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion();
        await using var app = builder.Build();
        app.UseFurion();
        app.MapGet("/host-conflict", static () => "ok");

        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();

        var exception = (await Assert.That(() => source.Add(Endpoint("/host-conflict", "GET", FurionPluginMountSlot.Root, "site-a"))).ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Code).IsEqualTo("route.mapping_conflict");
    }

    /// <summary>
    /// 构造宿主端点
    /// </summary>
    /// <param name="pattern">路由模板</param>
    /// <param name="method">HTTP 谓词，空表示任意谓词</param>
    /// <returns>路由端点</returns>
    private static RouteEndpoint HostEndpoint(string pattern, string? method)
    {
        var builder = new RouteEndpointBuilder(static _ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0);
        if (method is not null)
        {
            builder.Metadata.Add(new HttpMethodMetadata([method]));
        }

        return (RouteEndpoint)builder.Build();
    }

    /// <summary>
    /// 只提供固定宿主端点的数据源
    /// </summary>
    /// <param name="endpoint">宿主端点</param>
    private sealed class HostEndpointDataSource(RouteEndpoint endpoint) : EndpointDataSource
    {
        /// <inheritdoc />
        public override IReadOnlyList<Endpoint> Endpoints { get; } = [endpoint];

        /// <inheritdoc />
        public override IChangeToken GetChangeToken() => new CancellationChangeToken(CancellationToken.None);
    }

    /// <summary>
    /// 验证替换后的端点仍能按插件标识整批移除
    /// </summary>
    /// <remarks>
    /// 替换必须同步插件索引，否则按插件移除会落空。
    /// </remarks>
    [Test]
    public async Task Replace_ThenRemovePlugin_RemovesEndpoint()
    {
        using var source = new FurionPluginEndpointDataSource();
        var original = Endpoint("/replace-me", "GET", FurionPluginMountSlot.Plugin, "replace-demo");
        source.Add(original);
        var replacement = Endpoint("/replace-me-v2", "GET", FurionPluginMountSlot.Plugin, "replace-demo");

        source.Replace(original, replacement);

        await Assert.That(source.Endpoints).Contains(replacement);
        await Assert.That(source.RemovePlugin("replace-demo")).IsTrue();
        await Assert.That(source.Endpoints).DoesNotContain(replacement);
        await Assert.That(source.Endpoints.Any(endpoint =>
            endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId == "replace-demo")).IsFalse();
    }

    /// <summary>
    /// 构造带归属元数据的端点
    /// </summary>
    /// <param name="pattern">路由模板</param>
    /// <param name="method">HTTP 谓词，空表示任意谓词</param>
    /// <param name="mount">挂载槽位</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="metadata">附加到端点的元数据</param>
    /// <returns>路由端点</returns>
    private static RouteEndpoint Endpoint(string pattern, string? method, FurionPluginMountSlot mount, string pluginId, params object[] metadata)
    {
        var builder = new RouteEndpointBuilder(static _ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0);
        if (method is not null)
        {
            builder.Metadata.Add(new HttpMethodMetadata([method]));
        }

        builder.Metadata.Add(new FurionPluginEndpointMetadata(pluginId, Mount: mount));
        foreach (var item in metadata)
        {
            builder.Metadata.Add(item);
        }

        return (RouteEndpoint)builder.Build();
    }
}
