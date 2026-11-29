// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Routing;

namespace Furion.Web.Endpoints;

/// <summary>
/// 宿主根路由数据源快照
/// </summary>
internal sealed class FurionRootRouteTable
{
    /// <summary>
    /// 路由数据源快照
    /// </summary>
    private IReadOnlyList<EndpointDataSource> _sources = [];

    /// <summary>
    /// 路由数据源快照
    /// </summary>
    public IReadOnlyList<EndpointDataSource> Sources => Volatile.Read(ref _sources);

    /// <summary>
    /// 保存路由数据源快照
    /// </summary>
    /// <param name="sources">路由数据源</param>
    public void SetSources(IReadOnlyList<EndpointDataSource> sources) => Volatile.Write(ref _sources, sources ?? []);
}
