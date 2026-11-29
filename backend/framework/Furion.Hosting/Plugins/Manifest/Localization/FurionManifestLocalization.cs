// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest.Localization;

/// <summary>
/// 清单多语言覆盖声明
/// </summary>
/// <remarks>
/// 对应插件包根目录的 furion-plugin.{culture}.json 文件。
/// 只允许覆盖 <c>name</c>、<c>description</c> 与 <c>endpoints</c> 三类字段。
/// 其余字段出现即拒绝。
/// </remarks>
public sealed class FurionManifestLocalization
{
    /// <summary>
    /// 插件展示名称
    /// </summary>
    /// <remarks>
    /// 覆盖基清单的 <c>name</c> 字段，未提供时保留基清单的值。
    /// </remarks>
    public string? Name { get; init; }

    /// <summary>
    /// 插件功能描述
    /// </summary>
    /// <remarks>
    /// 覆盖基清单的 <c>description</c> 字段，未提供时保留基清单的值。
    /// </remarks>
    public string? Description { get; init; }

    /// <summary>
    /// 端点多语言覆盖清单
    /// </summary>
    /// <remarks>
    /// 按 HTTP 方法与路径逐条覆盖基清单里的端点描述，默认空列表。
    /// </remarks>
    public IReadOnlyList<FurionManifestEndpointLocalization> Endpoints { get; init; } = [];
}
