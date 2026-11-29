// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 自动发现观测的配置项
/// </summary>
/// <remarks>
/// 配置节 Furion:Discovery。
/// 观测记录只记标识与名称，不含参数与载荷。
/// </remarks>
public sealed class FurionDiscoveryOptions
{
    /// <summary>
    /// 是否写入发现观测记录
    /// </summary>
    /// <remarks>
    /// 默认真。
    /// 关闭后不再写入新记录，已有记录仍可查询。
    /// 自动发现本身照常执行。
    /// </remarks>
    [ConfigurationKeyName("Enabled")]
    public bool DiscoveryEnabled { get; set; } = true;

    /// <summary>
    /// 单个插件最多保留多少条记录
    /// </summary>
    /// <remarks>
    /// 写满后新记录会挤掉最旧的记录。
    /// 默认 1024。
    /// </remarks>
    public int PerPluginRecordLimit { get; set; } = FurionDefaults.DiscoveryPerPluginRecordLimit;

    /// <summary>
    /// 所有插件合计最多保留多少条记录
    /// </summary>
    /// <remarks>
    /// 默认 8192。
    /// </remarks>
    public int GlobalRecordLimit { get; set; } = FurionDefaults.DiscoveryGlobalRecordLimit;

    /// <summary>
    /// 单次查询最多返回多少条
    /// </summary>
    /// <remarks>
    /// 默认 512。
    /// </remarks>
    public int QueryResultLimit { get; set; } = FurionDefaults.DiscoveryQueryResultLimit;

    /// <summary>
    /// 校验三个上限是否都是正数
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">三个上限中任意一个不是正数时抛出</exception>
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
    }
}
