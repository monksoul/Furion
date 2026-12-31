// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 看门狗观测存储
/// </summary>
/// <remarks>
/// 默认内置内存存储。
/// 宿主可经原生 DI 整体替换。
/// 实现必须线程安全，允许并发登记、查询与清理。
/// </remarks>
public interface IFurionWatchdogMonitorStore
{
    /// <summary>
    /// 登记一条超时记录
    /// </summary>
    /// <remarks>
    /// 观测停用时不记录。
    /// 单插件满上限时丢本分组最旧的一条，全局满上限时丢全局最旧记录后照常写入。
    /// </remarks>
    /// <param name="record">超时记录</param>
    void RecordTimeout(FurionWatchdogTimeoutRecord record);

    /// <summary>
    /// 查询超时记录
    /// </summary>
    /// <remarks>
    /// 结果按登记先后倒序排列。
    /// </remarks>
    /// <param name="query">查询过滤条件，含插件标识过滤</param>
    /// <returns>按时间倒序排列的超时记录</returns>
    IReadOnlyList<FurionWatchdogTimeoutRecord> QueryTimeouts(FurionWatchdogTimeoutQuery query);

    /// <summary>
    /// 统计当前保留的超时记录数
    /// </summary>
    /// <remarks>
    /// 不受单次查询返回上限影响。
    /// </remarks>
    /// <returns>保留的超时记录总数</returns>
    int CountTimeouts();

    /// <summary>
    /// 登记一条执行中守卫
    /// </summary>
    /// <remarks>
    /// 返回这个守卫槽的不透明令牌，注销时原样传回。
    /// 观测停用或守卫总数已满时不登记，返回空。
    /// </remarks>
    /// <param name="guard">执行中守卫记录</param>
    /// <returns>守卫令牌，未登记时为空</returns>
    string? RegisterGuard(FurionWatchdogGuardRecord guard);

    /// <summary>
    /// 注销一条执行中守卫
    /// </summary>
    /// <remarks>
    /// 按登记返回的令牌精确注销，不影响同插件同范围的其他在途守卫。
    /// 令牌为空或已注销时不做处理。
    /// </remarks>
    /// <param name="guardToken">登记时返回的守卫令牌</param>
    void CompleteGuard(string? guardToken);

    /// <summary>
    /// 读取执行中守卫快照
    /// </summary>
    /// <param name="pluginId">归属插件标识，空表示全部插件</param>
    /// <returns>执行中守卫记录清单</returns>
    IReadOnlyList<FurionWatchdogGuardRecord> GetGuards(string? pluginId);

    /// <summary>
    /// 清理归属插件的全部记录与守卫
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    void Remove(string pluginId);
}
