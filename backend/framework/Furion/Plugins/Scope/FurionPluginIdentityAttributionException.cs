// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 插件请求别的插件身份被拒绝时抛出的异常
/// </summary>
/// <remarks>
/// 插件只能解析自己的身份。
/// </remarks>
/// <param name="callerPluginId">调用方插件标识</param>
/// <param name="requestedPluginId">被点名的插件标识</param>
internal sealed class FurionPluginIdentityAttributionException(string callerPluginId, string requestedPluginId) : FurionException(AttributionDeniedCode, $"Plugin '{callerPluginId}' requested the identity of plugin '{requestedPluginId}'. A plugin may only resolve its own identity; cross-plugin identity minting is denied.")
{
    /// <summary>
    /// 稳定错误码
    /// </summary>
    internal const string AttributionDeniedCode = FurionDefaults.PluginIdentityAttributionDeniedCode;

    /// <summary>
    /// 调用方插件标识
    /// </summary>
    public string CallerPluginId { get; } = callerPluginId;

    /// <summary>
    /// 被点名的插件标识
    /// </summary>
    public string RequestedPluginId { get; } = requestedPluginId;
}
