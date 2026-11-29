// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.PagesPlugin2;

/// <summary>
/// 页面验收插件按请求作用域服务实现
/// </summary>
/// <remarks>
/// Marker 固定为 pages-plugin2，InstanceId 每个实例一个新值。
/// </remarks>
public sealed class PagesPluginScopedService : IPagesPluginScopedService
{
    /// <inheritdoc />
    public string Marker => "pages-plugin2";

    /// <inheritdoc />
    public string InstanceId { get; } = Guid.NewGuid().ToString("N");
}
