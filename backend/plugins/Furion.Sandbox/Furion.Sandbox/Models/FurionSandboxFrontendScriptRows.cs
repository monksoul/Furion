// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 控制台展示的前端脚本注入项
/// </summary>
/// <param name="TargetPluginId">目标插件标识，空表示全部插件</param>
/// <param name="Placement">插入位置，head 或 body</param>
/// <param name="Content">要插入的 HTML 片段</param>
/// <param name="Title">脚本标题，可为空</param>
public sealed record FurionSandboxFrontendScriptRow(string? TargetPluginId, string Placement, string Content, string? Title);

/// <summary>
/// 前端脚本注入读取结果
/// </summary>
/// <param name="Items">按配置顺序排列的脚本清单</param>
/// <param name="Storage">配置存储形态，file 为落盘，memory 为仅进程内存</param>
public sealed record FurionSandboxFrontendScriptsResult(IReadOnlyList<FurionSandboxFrontendScriptRow> Items, string Storage);

/// <summary>
/// 前端脚本注入写入请求
/// </summary>
/// <param name="Items">新的脚本清单，整体替换当前配置</param>
public sealed record FurionSandboxFrontendScriptsWriteRequest(IReadOnlyList<FurionSandboxFrontendScriptInput>? Items);

/// <summary>
/// 写入请求里的单条脚本
/// </summary>
/// <param name="TargetPluginId">目标插件标识，空表示全部插件</param>
/// <param name="Placement">插入位置，head 或 body</param>
/// <param name="Content">要插入的 HTML 片段</param>
/// <param name="Title">脚本标题，可为空</param>
public sealed record FurionSandboxFrontendScriptInput(string? TargetPluginId, string? Placement, string? Content, string? Title = null);

/// <summary>
/// 前端脚本注入写入结果
/// </summary>
/// <param name="Changed">是否实际变更</param>
/// <param name="ChangedKeys">实际改动的配置键数量</param>
public sealed record FurionSandboxFrontendScriptsWriteResult(bool Changed, int ChangedKeys);
