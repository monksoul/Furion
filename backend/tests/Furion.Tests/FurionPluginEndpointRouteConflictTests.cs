// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 插件端点同路由冲突的测试
/// </summary>
/// <remarks>
/// 普通插件槽内，声明式端点与同一插件的控制器端点不能同方法同模板。
/// 同插件数据源内的重复登记仍按既有隔离规则保留，不在本类改变。
/// </remarks>
public sealed class FurionPluginEndpointRouteConflictTests
{
    /// <summary>
    /// 验证不同插件的同形状路由互不冲突
    /// </summary>
    [Test]
    public async Task PluginEndpoint_SameRouteDifferentPlugin_Allowed()
    {
        using var dataSource = new FurionPluginEndpointDataSource();

        dataSource.Add(CreateEndpoint("first", "/furion/first/status", "GET"));
        dataSource.Add(CreateEndpoint("second", "/furion/second/status", "GET"));

        await Assert.That(dataSource.Endpoints.Count).IsEqualTo(2);
    }

    /// <summary>
    /// 验证与同插件控制器端点同方法同模板时拒绝
    /// </summary>
    [Test]
    public async Task PluginEndpoint_ConflictsWithSamePluginControllerRoute_Rejected()
    {
        using var dataSource = new FurionPluginEndpointDataSource();
        dataSource.AttachHostDataSources([new StubDataSource([CreateEndpoint("demo", "/furion/demo/Hot/ping", "GET")])]);

        var exception = (await Assert.That(() => dataSource.Add(CreateEndpoint("demo", "/furion/demo/Hot/ping", "GET")))
            .ThrowsExactly<FurionPluginRouteMappingException>())!;

        await Assert.That(exception.Message).Contains("controller or minimal API endpoint");
    }

    /// <summary>
    /// 验证与别的插件控制器同形状路由不冲突
    /// </summary>
    [Test]
    public async Task PluginEndpoint_SameRouteControllerOfOtherPlugin_Allowed()
    {
        using var dataSource = new FurionPluginEndpointDataSource();
        dataSource.AttachHostDataSources([new StubDataSource([CreateEndpoint("other", "/furion/demo/Hot/ping", "GET")])]);

        dataSource.Add(CreateEndpoint("demo", "/furion/demo/Hot/ping", "GET"));

        await Assert.That(dataSource.Endpoints.Count).IsEqualTo(1);
    }

    /// <summary>
    /// 创建带插件归属与方法约束的路由端点
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="pattern">完整路由模板</param>
    /// <param name="method">HTTP 方法</param>
    /// <returns>路由端点</returns>
    private static RouteEndpoint CreateEndpoint(string pluginId, string pattern, string method)
    {
        var metadata = new EndpointMetadataCollection(
            new FurionPluginEndpointMetadata(pluginId),
            new HttpMethodMetadata([method]));

        return new RouteEndpoint(static _ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0, metadata, pattern);
    }

    /// <summary>
    /// 只返回固定端点集合的数据源假件
    /// </summary>
    /// <param name="endpoints">端点集合</param>
    private sealed class StubDataSource(IReadOnlyList<Endpoint> endpoints) : EndpointDataSource
    {
        /// <inheritdoc />
        public override IReadOnlyList<Endpoint> Endpoints => endpoints;

        /// <inheritdoc />
        public override IChangeToken GetChangeToken() => NullChangeToken.Singleton;
    }
}
