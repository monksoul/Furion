// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Endpoints;

/// <summary>
/// 宿主启动时校验根槽端点冲突
/// </summary>
/// <remarks>
/// 冲突时宿主启动失败。
/// </remarks>
/// <param name="table">根路由数据源快照</param>
internal sealed class FurionRootRouteConflictHostedService(FurionRootRouteTable table) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        FurionRootRouteConflictValidator.Validate(table.Sources);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
