// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 待清理插件的一条记录
/// </summary>
/// <remarks>
/// 放弃后不再清扫，残留目录需要人工删除。
/// </remarks>
internal sealed class FurionPendingCleanupEntry
{
    /// <summary>
    /// 插件标识，默认空
    /// </summary>
    public string PluginId { get; set; } = string.Empty;

    /// <summary>
    /// 是否一并删除插件数据目录，默认假
    /// </summary>
    public bool RemoveData { get; set; }

    /// <summary>
    /// 是否一并删除持久化插件记录，默认假
    /// </summary>
    public bool RemoveRecord { get; set; }

    /// <summary>
    /// 条目登记时刻，未知时为零值
    /// </summary>
    public DateTimeOffset RecordedAt { get; set; }

    /// <summary>
    /// 连续删除失败次数
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// 是否已放弃清理，达到上限后为真，默认假
    /// </summary>
    public bool Abandoned { get; set; }
}
