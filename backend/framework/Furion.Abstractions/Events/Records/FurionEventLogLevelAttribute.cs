// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events.Records;

/// <summary>
/// 事件记录级别声明
/// </summary>
/// <remarks>
/// 未标注的事件按 <see cref="LogLevel.Information" /> 级别记录。
/// 达到 <see cref="LogLevel.Warning" /> 及以上级别的事件不会被普通事件挤出。
/// </remarks>
/// <param name="level">事件级别</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class FurionEventLogLevelAttribute(LogLevel level) : Attribute
{
    /// <summary>
    /// 事件级别
    /// </summary>
    public LogLevel Level { get; } = level;
}
