// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 运行时配置分层视图
/// </summary>
/// <remarks>
/// 机密键的值一律为空。
/// </remarks>
/// <param name="Entries">配置项清单</param>
/// <param name="Storage">配置存储形态，file 为落盘，memory 为仅进程内存</param>
public sealed record FurionSandboxSettingsResult(IReadOnlyList<FurionSandboxSettingsEntry> Entries, string Storage);

/// <summary>
/// 单条运行时配置项
/// </summary>
/// <param name="Key">配置键全路径</param>
/// <param name="Value">配置值，机密键为空</param>
/// <param name="Provider">配置来源</param>
/// <param name="IsSecret">是否机密键</param>
/// <param name="IsOverridden">是否被更高优先级的来源覆盖</param>
/// <param name="Origin">配置来自哪里，文件物理路径或来源短名</param>
public sealed record FurionSandboxSettingsEntry(string Key, string? Value, string Provider, bool IsSecret, bool IsOverridden, string Origin)
{
    /// <summary>
    /// 是否已配置值，默认假
    /// </summary>
    public bool IsConfigured { get; init; }
}

/// <summary>
/// 运行时配置写入结果
/// </summary>
/// <param name="Key">配置键全路径</param>
/// <param name="Changed">是否实际变更</param>
/// <param name="Note">写入结果说明，说明重启后能否保留或未应用原因</param>
public sealed record FurionSandboxSettingsWriteResult(string Key, bool Changed, string Note);
