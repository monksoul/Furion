// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件商业许可声明
/// </summary>
/// <remarks>
/// <c>required</c> 为真表示付费插件。
/// 激活时必须校验官方市场签发的许可，许可绑定宿主、插件与版本。
/// 不声明即免费插件，激活不校验许可。
/// </remarks>
public sealed class FurionPluginLicensing
{
    /// <summary>
    /// 是否必须持有宿主绑定许可才能激活
    /// </summary>
    /// <remarks>
    /// 默认假，即不需要许可。
    /// 为真时缺少有效许可一律拒绝激活。
    /// </remarks>
    [JsonPropertyName("required")]
    public bool Required { get; init; }
}
