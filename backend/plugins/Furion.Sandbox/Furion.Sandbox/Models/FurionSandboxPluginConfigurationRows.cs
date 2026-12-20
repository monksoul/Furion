// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 插件配置节的 JSON 文档视图
/// </summary>
/// <remarks>
/// 机密键的值固定为空。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Json">配置节的 JSON 对象文本</param>
/// <param name="SecretKeys">机密键清单，相对插件配置节</param>
/// <param name="Storage">配置存储形态，file 为落盘，memory 为仅进程内存</param>
public sealed record FurionSandboxPluginConfigurationResult(string PluginId, string Json, IReadOnlyList<string> SecretKeys, string Storage);

/// <summary>
/// 插件配置节的写入结果
/// </summary>
/// <param name="PluginId">插件标识</param>
/// <param name="Changed">是否实际变更</param>
public sealed record FurionSandboxPluginConfigurationWriteResult(string PluginId, bool Changed);
