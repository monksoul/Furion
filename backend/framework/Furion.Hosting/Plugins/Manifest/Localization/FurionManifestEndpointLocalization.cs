// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest.Localization;

/// <summary>
/// 端点多语言覆盖声明
/// </summary>
/// <remarks>
/// 按 HTTP 方法与路径匹配基清单里的端点。
/// 只覆盖端点的描述文案。
/// </remarks>
public sealed class FurionManifestEndpointLocalization
{
    /// <summary>
    /// HTTP 方法
    /// </summary>
    /// <remarks>
    /// 如 GET、POST、PUT、DELETE。
    /// </remarks>
    public required string Method { get; init; }

    /// <summary>
    /// 端点路径
    /// </summary>
    /// <remarks>
    /// 相对路径，必须与基清单里的端点路径一致。
    /// </remarks>
    public required string Path { get; init; }

    /// <summary>
    /// 覆盖后的描述文案
    /// </summary>
    /// <remarks>
    /// 未提供时保留基清单的描述。
    /// </remarks>
    public string? Description { get; init; }
}
