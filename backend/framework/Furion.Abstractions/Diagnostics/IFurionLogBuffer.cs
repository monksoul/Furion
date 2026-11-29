// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 最近日志的只读查询接口
/// </summary>
/// <remarks>
/// 日志只在内存里，进程退出就没了。
/// 条数有上限，写满后最旧的记录先丢。
/// </remarks>
public interface IFurionLogBuffer
{
    /// <summary>
    /// 缓冲里当前的日志条数
    /// </summary>
    int Count { get; }

    /// <summary>
    /// 按条件分页查最近的日志
    /// </summary>
    /// <param name="level">按日志级别精确过滤，传空不过滤</param>
    /// <param name="category">按来源分类做包含匹配，忽略大小写，传空不过滤</param>
    /// <param name="search">在消息和异常文本里搜索，忽略大小写，传空不过滤</param>
    /// <param name="page">页码，从 1 开始</param>
    /// <param name="pageSize">每页返回的条数，最大 500</param>
    /// <returns>当前页日志与过滤后总条数</returns>
    (IReadOnlyList<FurionLogRecord> Items, int Total) Query(LogLevel? level, string? category, string? search, int page, int pageSize);
}
