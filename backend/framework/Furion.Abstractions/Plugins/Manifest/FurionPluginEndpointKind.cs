// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件端点的载荷来源
/// </summary>
/// <remarks>
/// 一个端点只允许一种来源，三种来源在 <see cref="FurionPluginEndpoint" /> 上互斥。
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<FurionPluginEndpointKind>))]
public enum FurionPluginEndpointKind
{
    /// <summary>
    /// 未声明来源或声明了多种来源
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 处理器端点
    /// </summary>
    Handler = 1,

    /// <summary>
    /// 包内静态文件端点
    /// </summary>
    File = 2,

    /// <summary>
    /// 内联文本端点
    /// </summary>
    Text = 3
}
