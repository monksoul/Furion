// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 保存与查询发现记录的地方
/// </summary>
/// <remarks>
/// 默认使用内存实现，宿主可以注册自己的实现替换。
/// 实现可以读写磁盘或远端，但不得阻塞调用线程。
/// 写入、删除、查询都可取消。
/// </remarks>
public interface IFurionDiscoveryStore
{
    /// <summary>
    /// 写入一条发现记录
    /// </summary>
    /// <param name="record">要写入的发现记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task WriteAsync(FurionDiscoveryRecord record, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把插件在指定契约上的生效记录标记为被覆盖
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contractTypeName">契约类型全名</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task SupersedeAsync(string pluginId, string contractTypeName, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除某个插件的全部发现记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task RemoveAsync(string pluginId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按过滤条件读取发现记录
    /// </summary>
    /// <param name="query">过滤条件与返回上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最近写入在前的记录清单</returns>
    /// <exception cref="ArgumentNullException">查询条件为空时抛出</exception>
    ValueTask<IReadOnlyList<FurionDiscoveryRecord>> QueryAsync(FurionDiscoveryQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// 汇总发现记录状态
    /// </summary>
    /// <param name="pluginId">归属插件标识，空表示全部插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>状态计数与汇总时刻</returns>
    ValueTask<FurionDiscoverySummary> SummarizeAsync(string? pluginId, CancellationToken cancellationToken = default);
}
