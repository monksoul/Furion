// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Storage;

/// <summary>
/// 插件记录存储
/// </summary>
internal interface IFurionPluginStore
{
    /// <summary>
    /// 加载全部插件记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件记录清单</returns>
    Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 最近一次加载时被隔离的记录对应插件标识
    /// </summary>
    /// <remarks>
    /// 没有隔离记录时为空集合。
    /// 孤儿安装目录清扫据此保留隔离记录对应的安装目录。
    /// </remarks>
    IReadOnlySet<string> QuarantinedPluginIds => new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// 保存插件记录
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken);

    /// <summary>
    /// 删除插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task DeleteAsync(string pluginId, CancellationToken cancellationToken);
}
