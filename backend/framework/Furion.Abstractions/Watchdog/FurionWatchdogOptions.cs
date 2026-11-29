// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 看门狗观测选项
/// </summary>
/// <remarks>
/// 配置节 <c>Furion:Watchdog</c>。
/// 只配置观测记录与查询的上界和开关，执行限时归其他分组选项。
/// </remarks>
public sealed class FurionWatchdogOptions
{
    /// <summary>
    /// 是否启用观测记录与查询
    /// </summary>
    /// <remarks>
    /// 默认真。
    /// 关闭后不再记录超时与守卫，限时执行不受影响，查询返回空清单。
    /// </remarks>
    [ConfigurationKeyName("Enabled")]
    public bool WatchdogEnabled { get; set; } = true;

    /// <summary>
    /// 单插件超时记录上限
    /// </summary>
    /// <remarks>
    /// 默认 1024。
    /// 满了丢最旧的一条。
    /// </remarks>
    public int PerPluginRecordLimit { get; set; } = FurionDefaults.WatchdogPerPluginRecordLimit;

    /// <summary>
    /// 全局超时记录上限
    /// </summary>
    /// <remarks>
    /// 默认 8192。
    /// </remarks>
    public int GlobalRecordLimit { get; set; } = FurionDefaults.WatchdogGlobalRecordLimit;

    /// <summary>
    /// 单次查询返回上限
    /// </summary>
    /// <remarks>
    /// 默认 512。
    /// </remarks>
    public int QueryResultLimit { get; set; } = FurionDefaults.WatchdogQueryResultLimit;

    /// <summary>
    /// 执行中守卫登记上限
    /// </summary>
    /// <remarks>
    /// 默认 4096。
    /// </remarks>
    public int ActiveGuardLimit { get; set; } = FurionDefaults.WatchdogActiveGuardLimit;

    /// <summary>
    /// 校验四个上界都为正数
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">任一上界不是正数时抛出</exception>
    internal void Validate()
    {
        if (PerPluginRecordLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(PerPluginRecordLimit));
        }

        if (GlobalRecordLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(GlobalRecordLimit));
        }

        if (QueryResultLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(QueryResultLimit));
        }

        if (ActiveGuardLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ActiveGuardLimit));
        }
    }
}
