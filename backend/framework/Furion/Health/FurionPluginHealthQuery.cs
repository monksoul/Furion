// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Health;

/// <summary>
/// 按需查询插件实时健康的服务
/// </summary>
/// <remarks>
/// 每次查询都当场执行检查，不缓存结果。
/// 管理面可以反复轮询。
/// </remarks>
/// <param name="executor">健康检查执行器</param>
internal sealed class FurionPluginHealthQuery(FurionPluginHealthCheckExecutor executor)
{
    /// <summary>
    /// 查询单个插件实时健康报告
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>健康报告，插件未运行或未启用时为空</returns>
    public Task<FurionPluginHealthReport?> GetHealthAsync(string pluginId, CancellationToken cancellationToken = default) =>
        executor.EvaluateOneAsync(pluginId, cancellationToken);

    /// <summary>
    /// 检查全部运行插件的实时健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>各运行插件健康报告</returns>
    public async Task<IReadOnlyList<FurionPluginHealthReport>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
        await executor.EvaluateAllAsync(cancellationToken).ConfigureAwait(false);
}
