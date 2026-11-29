// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Events;

/// <summary>
/// 查询最近事件的只读缓冲
/// </summary>
/// <remarks>
/// 保留最近发生的事件，条数有上限。
/// 达到 <see cref="LogLevel.Warning" /> 级别的事件不会被普通事件挤出。
/// 本接口只读，不能往里写事件。
/// </remarks>
public interface IFurionEventBuffer
{
    /// <summary>
    /// 缓冲里当前的事件总条数
    /// </summary>
    int Count { get; }

    /// <summary>
    /// 是否采集新事件
    /// </summary>
    /// <remarks>
    /// 为假时新事件不写入缓冲，已有记录仍可查询。
    /// </remarks>
    bool CaptureEnabled { get; }

    /// <summary>
    /// 分页查询最近事件
    /// </summary>
    /// <param name="pluginId">按插件标识精确过滤，传空表示不过滤</param>
    /// <param name="eventType">按事件类型全名精确过滤，传空表示不过滤</param>
    /// <param name="level">按严重级别精确过滤，传空表示不过滤</param>
    /// <param name="page">页码，从 1 开始</param>
    /// <param name="pageSize">每页条数，最大 500</param>
    /// <returns>当前页事件与过滤后总条数</returns>
    (IReadOnlyList<FurionEventRecord> Items, int Total) Query(string? pluginId, string? eventType, LogLevel? level, int page, int pageSize);
}
