// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 插件清单文件集合
/// </summary>
/// <remarks>
/// 序列化后属性名为 camelCase。
/// 基础清单在前，多语言覆盖文件按语言名排序。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Documents">清单文件清单</param>
public sealed record FurionSandboxPluginManifest(
    string PluginId,
    IReadOnlyList<FurionSandboxPluginManifestDocument> Documents);

/// <summary>
/// 插件清单文件
/// </summary>
/// <remarks>
/// 内容为插件安装目录中的原始文件文本。
/// </remarks>
/// <param name="FileName">文件名</param>
/// <param name="Culture">语言名，基础清单为空</param>
/// <param name="Content">原始 JSON 文本</param>
public sealed record FurionSandboxPluginManifestDocument(
    string FileName,
    string? Culture,
    string Content);
