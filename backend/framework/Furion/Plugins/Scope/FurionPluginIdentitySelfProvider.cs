// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 只认本插件标识的身份提供器
/// </summary>
/// <remarks>
/// 请求别的插件身份时抛出异常，记一条安全审计。
/// 日志记录器为空时不写审计日志。
/// </remarks>
/// <param name="pluginId">归属插件标识</param>
/// <param name="identities">宿主身份提供器</param>
/// <param name="securityLogger">安全审计日志记录器，默认空，为空时不写日志</param>
internal sealed class FurionPluginIdentitySelfProvider(string pluginId, IFurionPluginIdentityProvider identities, ILogger? securityLogger = null) : IFurionPluginIdentityProvider
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">请求的插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">请求的插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginIdentityAttributionException">点名的插件标识不是本插件时抛出</exception>
    public IFurionPluginIdentity Get(string requestedPluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedPluginId);
        if (!string.Equals(requestedPluginId, pluginId, StringComparison.Ordinal))
        {
            FurionSecurityAudit.Denied(FurionSecurityAudit.AttributionDeniedReason, pluginId, $"requested identity={requestedPluginId}", securityLogger);
            throw new FurionPluginIdentityAttributionException(requestedPluginId, pluginId);
        }

        return identities.Get(requestedPluginId);
    }
}
