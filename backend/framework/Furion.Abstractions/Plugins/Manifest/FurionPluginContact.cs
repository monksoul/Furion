// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件联系方式
/// </summary>
public sealed class FurionPluginContact
{
    /// <summary>
    /// 联系邮箱
    /// </summary>
    /// <remarks>
    /// 可为空，填写后必须符合邮箱格式。
    /// </remarks>
    [JsonPropertyName("email")]
    public string? Email { get; init; }

    /// <summary>
    /// 联系网址
    /// </summary>
    /// <remarks>
    /// 必须是绝对的 HTTP 或 HTTPS 地址。
    /// </remarks>
    [JsonPropertyName("url")]
    public string? Url { get; init; }
}
