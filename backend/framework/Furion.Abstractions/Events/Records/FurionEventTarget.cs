// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;

namespace Furion.Events.Records;

/// <summary>
/// 事件定向发布的收件人
/// </summary>
/// <remarks>
/// 定向发布只把事件发给指定插件。
/// 插件标识必填，租户标识可以不填。
/// </remarks>
public sealed class FurionEventTarget
{
    /// <summary>
    /// 初始化事件定向目标
    /// </summary>
    /// <param name="pluginId">目标插件标识</param>
    /// <param name="tenantId">目标租户标识，默认空表示按发布方当前租户解析</param>
    /// <exception cref="ArgumentException">目标插件标识非法或目标租户标识为空白时抛出</exception>
    /// <exception cref="FurionTenantException">目标租户标识格式不合法时抛出</exception>
    public FurionEventTarget(string pluginId, string? tenantId = null)
    {
        if (!FurionPluginIds.IsValid(pluginId))
        {
            throw new ArgumentException("The target plugin id must be lowercase letters, digits and hyphens.", nameof(pluginId));
        }

        PluginId = pluginId!;
        TenantId = tenantId is null ? null : new FurionTenantIdentity(tenantId).TenantId;
    }

    /// <summary>
    /// 目标插件标识
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 目标租户标识
    /// </summary>
    /// <remarks>
    /// 为空表示按发布方当前租户解析。
    /// </remarks>
    public string? TenantId { get; }
}
