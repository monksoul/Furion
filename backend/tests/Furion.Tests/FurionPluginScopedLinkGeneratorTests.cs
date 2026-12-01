// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;
using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Routing;

namespace Furion.Tests;

/// <summary>
/// 插件作用域链接生成器测试
/// </summary>
/// <remarks>
/// 命名路由不注入插件标识，动作地址注入插件标识。
/// 非 HTTP 上下文按环境插件标识注入。
/// </remarks>
public sealed class FurionPluginScopedLinkGeneratorTests
{
    /// <summary>
    /// 验证宿主命名路由不注入插件标识
    /// </summary>
    [Test]
    public async Task NamedRoute_DoesNotInjectPluginId()
    {
        var inner = new RecordingLinkGenerator();
        var accessor = new HttpContextAccessor { HttpContext = PluginContext() };
        var generator = new FurionPluginScopedLinkGenerator(inner, accessor);
        var address = new RouteValuesAddress { RouteName = "host-route" };

        _ = generator.GetPathByAddress(accessor.HttpContext!, address, new RouteValueDictionary());

        await Assert.That(inner.Values).IsNotNull();
        await Assert.That(inner.Values!).DoesNotContainKey(FurionDefaults.PluginRouteValueName);
    }

    /// <summary>
    /// 验证匿名动作地址仍注入插件标识
    /// </summary>
    [Test]
    public async Task ActionAddress_InjectsPluginId()
    {
        var inner = new RecordingLinkGenerator();
        var accessor = new HttpContextAccessor { HttpContext = PluginContext() };
        var generator = new FurionPluginScopedLinkGenerator(inner, accessor);
        var address = new RouteValuesAddress { ExplicitValues = new RouteValueDictionary() };

        _ = generator.GetPathByAddress(accessor.HttpContext!, address, new RouteValueDictionary());

        await Assert.That(inner.Values).IsNotNull();
        await Assert.That(inner.Values![FurionDefaults.PluginRouteValueName]).IsEqualTo("acme");
    }

    /// <summary>
    /// 验证非 HTTP 上下文按环境插件标识注入
    /// </summary>
    [Test]
    public async Task LinkGeneration_OutsideHttpContext_UsesAmbientPluginId()
    {
        var inner = new RecordingLinkGenerator();
        var generator = new FurionPluginScopedLinkGenerator(inner, new HttpContextAccessor());
        var address = new RouteValuesAddress { ExplicitValues = new RouteValueDictionary() };

        await FurionAmbientPluginContext.RunAsync("acme", () =>
        {
            _ = generator.GetPathByAddress(address, new RouteValueDictionary());
            return Task.CompletedTask;
        });

        await Assert.That(inner.Values).IsNotNull();
        await Assert.That(inner.Values![FurionDefaults.PluginRouteValueName]).IsEqualTo("acme");
    }

    /// <summary>
    /// 构造带插件端点元数据的请求上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext PluginContext()
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("acme", Mount: FurionPluginMountSlot.Plugin)),
            "plugin-endpoint"));
        return context;
    }

    /// <summary>
    /// 记录路由值的链接生成器
    /// </summary>
    private sealed class RecordingLinkGenerator : LinkGenerator
    {
        /// <summary>
        /// 最近一次路由值
        /// </summary>
        public RouteValueDictionary? Values { get; private set; }

        /// <inheritdoc />
        public override string? GetPathByAddress<TAddress>(HttpContext httpContext, TAddress address, RouteValueDictionary? values, RouteValueDictionary? ambientValues = null, PathString? pathBase = null, FragmentString fragment = default, LinkOptions? options = null)
        {
            Values = values;
            return "/generated";
        }

        /// <inheritdoc />
        public override string? GetUriByAddress<TAddress>(HttpContext httpContext, TAddress address, RouteValueDictionary? values, RouteValueDictionary? ambientValues = null, string? scheme = null, HostString? host = null, PathString? pathBase = null, FragmentString fragment = default, LinkOptions? options = null)
        {
            Values = values;
            return "/generated";
        }

        /// <inheritdoc />
        public override string? GetPathByAddress<TAddress>(TAddress address, RouteValueDictionary? values, PathString pathBase = default, FragmentString fragment = default, LinkOptions? options = null)
        {
            Values = values;
            return "/generated";
        }

        /// <inheritdoc />
        public override string? GetUriByAddress<TAddress>(TAddress address, RouteValueDictionary? values, string scheme, HostString host = default, PathString pathBase = default, FragmentString fragment = default, LinkOptions? options = null)
        {
            Values = values;
            return "/generated";
        }
    }
}
