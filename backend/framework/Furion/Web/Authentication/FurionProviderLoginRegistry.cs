// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 已激活认证方式的登记表
/// </summary>
/// <remarks>
/// 插件激活时登记认证方式，插件退役时移除。
/// 登记以插件标识为键，插件标识不区分大小写。
/// </remarks>
internal sealed class FurionProviderLoginRegistry
{
    /// <summary>
    /// 插件标识到登记信息的映射
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionAuthenticationProviderRegistration> _entries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 登记认证方式
    /// </summary>
    /// <param name="providerId">认证方式插件标识</param>
    /// <param name="displayName">显示名</param>
    /// <param name="supportsChallenge">是否支持跳转式认证</param>
    /// <param name="supportsSetup">是否支持首次初始化</param>
    /// <param name="loginRequestType">认证方式声明的登录请求体类型，空表示任意 JSON</param>
    /// <param name="tokenAuthorityPluginId">令牌签发域插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识或显示名为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识、显示名或签发域为空或只含空白时抛出</exception>
    public void Set(string providerId, string displayName, bool supportsChallenge, bool supportsSetup, Type? loginRequestType, string tokenAuthorityPluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenAuthorityPluginId);
        _entries[providerId] = new FurionAuthenticationProviderRegistration(
            providerId,
            displayName,
            supportsChallenge,
            supportsSetup,
            loginRequestType is null ? null : new WeakReference<Type>(loginRequestType),
            tokenAuthorityPluginId);
    }

    /// <summary>
    /// 移除认证方式的登记
    /// </summary>
    /// <param name="providerId">认证方式插件标识</param>
    public void Remove(string providerId) => _entries.TryRemove(providerId, out _);

    /// <summary>
    /// 读取当前全部登记项
    /// </summary>
    /// <returns>按插件标识排序的认证方式登记</returns>
    public IReadOnlyList<FurionAuthenticationProviderRegistration> Snapshot() =>
        [.. _entries.Values.OrderBy(static entry => entry.PluginId, StringComparer.Ordinal)];
}
