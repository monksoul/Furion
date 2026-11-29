// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 看门狗超时记录查询
/// </summary>
/// <remarks>
/// 过滤条件为空表示不过滤。
/// </remarks>
public sealed class FurionWatchdogTimeoutQuery
{
    /// <summary>
    /// 初始化看门狗超时记录查询
    /// </summary>
    /// <param name="pluginId">归属插件标识过滤，默认空表示不过滤</param>
    /// <param name="phase">阶段名过滤，默认空表示不过滤</param>
    /// <param name="sinceUtc">起始时间过滤，默认空表示不过滤</param>
    /// <param name="limit">单次返回上限，默认 512</param>
    /// <exception cref="ArgumentOutOfRangeException">上限不是正数时抛出</exception>
    public FurionWatchdogTimeoutQuery(string? pluginId = null, string? phase = null, DateTimeOffset? sinceUtc = null, int limit = 512)
    {
        PluginId = pluginId;
        Phase = phase;
        SinceUtc = sinceUtc;
        Limit = limit;
    }

    /// <summary>
    /// 归属插件标识过滤，空表示不过滤
    /// </summary>
    public string? PluginId { get; init; }

    /// <summary>
    /// 阶段名过滤，空表示不过滤
    /// </summary>
    public string? Phase { get; init; }

    /// <summary>
    /// 起始时间过滤，空表示不过滤
    /// </summary>
    public DateTimeOffset? SinceUtc { get; init; }

    /// <summary>
    /// 单次返回上限，默认 512
    /// </summary>
    /// <remarks>
    /// 必须为正数。
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">取值不是正数时抛出</exception>
    public int Limit
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    }
}
