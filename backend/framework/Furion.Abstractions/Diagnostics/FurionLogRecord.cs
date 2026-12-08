// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 日志缓冲里的一条日志
/// </summary>
/// <remarks>
/// 消息超过 <see cref="FurionDefaults.LogMessageMaxChars"/> 个字符、异常文本超过 <see cref="FurionDefaults.LogExceptionMaxChars"/> 个字符时会被截断。
/// </remarks>
public sealed record FurionLogRecord
{
    /// <summary>
    /// 创建一条日志记录
    /// </summary>
    /// <param name="logId">日志标识</param>
    /// <param name="timestampUtc">发生时刻，UTC</param>
    /// <param name="level">日志级别</param>
    /// <param name="message">日志消息</param>
    /// <param name="category">来源分类，来源类名或插件标识</param>
    /// <param name="exceptionText">异常文本，没有异常时为空</param>
    /// <param name="pluginId">归属插件标识，默认空表示大脑自身日志</param>
    /// <param name="properties">结构化属性，默认空表示没有属性</param>
    /// <exception cref="ArgumentNullException">消息或来源分类为 null 时抛出</exception>
    /// <exception cref="ArgumentException">消息或来源分类为空或只含空白时抛出</exception>
    public FurionLogRecord(Guid logId, DateTimeOffset timestampUtc, LogLevel level, string message, string category, string? exceptionText, string? pluginId = null,
        IReadOnlyDictionary<string, string?>? properties = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        LogId = logId;
        TimestampUtc = timestampUtc;
        Level = level;
        Message = message;
        Category = category;
        ExceptionText = exceptionText;
        PluginId = pluginId;
        Properties = properties;
    }

    /// <summary>
    /// 日志标识
    /// </summary>
    public Guid LogId { get; }

    /// <summary>
    /// 发生时刻，UTC
    /// </summary>
    public DateTimeOffset TimestampUtc { get; }

    /// <summary>
    /// 日志级别
    /// </summary>
    public LogLevel Level { get; }

    /// <summary>
    /// 日志消息
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// 来源分类，来源类名或插件标识
    /// </summary>
    public string Category { get; }

    /// <summary>
    /// 异常文本，没有异常时为空
    /// </summary>
    public string? ExceptionText { get; }

    /// <summary>
    /// 归属插件标识，大脑自身日志为空
    /// </summary>
    public string? PluginId { get; }

    /// <summary>
    /// 结构化属性
    /// </summary>
    /// <remarks>
    /// 键来自日志状态与作用域，敏感键的值以 <c>***</c> 掩码。
    /// 没有属性时为空。
    /// </remarks>
    public IReadOnlyDictionary<string, string?>? Properties { get; }
}
