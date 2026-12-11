// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 根槽端点冲突测试
/// </summary>
/// <remarks>
/// 根前端端点直接挂宿主根。
/// 与宿主控制器、页面或其他根槽端点的同方法同模板冲突时启动失败。
/// </remarks>
public sealed class FurionRootRouteConflictTests
{
    /// <summary>
    /// 验证根槽端点与宿主同方法同模板冲突
    /// </summary>
    [Test]
    public async Task Validate_RootPluginAndHostSameRoute_Throws()
    {
        var plugin = Endpoint("/api/demo", Root("root-plugin"), "GET");
        var host = Endpoint("/api/demo", null, "GET");

        var exception = (await Assert.That(() => FurionRootRouteConflictValidator.Validate([new FakeSource(plugin), new FakeSource(host)])).ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Message).Contains("root-plugin");
    }

    /// <summary>
    /// 验证不同 HTTP 方法不构成冲突
    /// </summary>
    [Test]
    public async Task Validate_DifferentMethods_DoesNotThrow()
    {
        var plugin = Endpoint("/api/demo", Root("root-plugin"), "GET");
        var host = Endpoint("/api/demo", null, "POST");

        await Assert.That(() => FurionRootRouteConflictValidator.Validate([new FakeSource(plugin), new FakeSource(host)])).ThrowsNothing();
    }

    /// <summary>
    /// 验证同一插件的重复端点不在本校验范围
    /// </summary>
    [Test]
    public async Task Validate_SamePlugin_DoesNotThrow()
    {
        var first = Endpoint("/api/demo", Root("root-plugin"), "GET");
        var second = Endpoint("/api/demo", Root("root-plugin"), "GET");

        await Assert.That(() => FurionRootRouteConflictValidator.Validate([new FakeSource(first), new FakeSource(second)])).ThrowsNothing();
    }

    /// <summary>
    /// 验证不同参数名但同形状的模板仍判为冲突
    /// </summary>
    [Test]
    public async Task Validate_ParameterNamesDiffer_Throws()
    {
        var plugin = Endpoint("/api/{id}", Root("root-plugin"), "GET");
        var host = Endpoint("/api/{name}", null, "GET");

        await Assert.That(() => FurionRootRouteConflictValidator.Validate([new FakeSource(plugin), new FakeSource(host)])).ThrowsExactly<FurionPluginRouteMappingException>();
    }

    /// <summary>
    /// 验证两个根槽插件的同模板端点冲突
    /// </summary>
    [Test]
    public async Task Validate_TwoRootPluginsSameRoute_Throws()
    {
        var first = Endpoint("/api/demo", Root("root-one"), "GET");
        var second = Endpoint("/api/demo", Root("root-two"), "GET");

        await Assert.That(() => FurionRootRouteConflictValidator.Validate([new FakeSource(first), new FakeSource(second)])).ThrowsExactly<FurionPluginRouteMappingException>();
    }

    /// <summary>
    /// 构造根槽端点元数据
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>端点元数据</returns>
    private static FurionPluginEndpointMetadata Root(string pluginId) =>
        new(pluginId, Mount: FurionPluginMountSlot.Root, PrefixBody: string.Empty);

    /// <summary>
    /// 构造路由端点
    /// </summary>
    /// <param name="pattern">路由模板</param>
    /// <param name="metadata">插件端点元数据，为空表示宿主端点</param>
    /// <param name="method">HTTP 方法</param>
    /// <returns>路由端点</returns>
    private static RouteEndpoint Endpoint(string pattern, FurionPluginEndpointMetadata? metadata, string method)
    {
        var builder = new RouteEndpointBuilder(static _ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0)
        {
            DisplayName = pattern
        };
        builder.Metadata.Add(new HttpMethodMetadata([method]));
        if (metadata is not null)
        {
            builder.Metadata.Add(metadata);
        }

        return (RouteEndpoint)builder.Build();
    }

    /// <summary>
    /// 固定端点数据源
    /// </summary>
    /// <param name="endpoints">端点清单</param>
    private sealed class FakeSource(params Endpoint[] endpoints) : EndpointDataSource
    {
        /// <inheritdoc />
        public override IReadOnlyList<Endpoint> Endpoints => endpoints;

        /// <inheritdoc />
        public override IChangeToken GetChangeToken() => NullChangeToken.Singleton;
    }

    /// <summary>
    /// 验证根槽冲突校验排在插件启动之后
    /// </summary>
    [Test]
    public async Task RootConflictValidation_StartsAfterPluginStartupHost()
    {
        using var app = TestHelpers.CreateApp();
        var hosted = app.App.Services.GetServices<IHostedService>().ToArray();

        var startupIndex = Array.FindIndex(hosted, static service => service is FurionPluginStartupHost);
        var conflictIndex = Array.FindIndex(hosted, static service => service is FurionRootRouteConflictHostedService);

        await Assert.That(startupIndex).IsGreaterThanOrEqualTo(0);
        await Assert.That(conflictIndex).IsGreaterThan(startupIndex)
            .Because("the root-slot conflict check must run after plugins are activated so that the route table is populated");
    }

}
