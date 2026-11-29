// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.PluginCall;

/// <summary>
/// 验签通过的调用方身份
/// </summary>
/// <param name="callerPluginId">调用方插件标识</param>
/// <param name="tenantId">调用方租户标识</param>
internal sealed class FurionPluginCallerFeature(string callerPluginId, string? tenantId) : IFurionPluginCallerFeature
{
    /// <inheritdoc />
    public string CallerPluginId { get; } = callerPluginId;

    /// <inheritdoc />
    public string? TenantId { get; } = tenantId;
}
