// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 已注册认证方式
/// </summary>
/// <remarks>
/// 由认证方式列表端点返回。
/// </remarks>
public sealed record FurionAuthenticationProvider
{
    /// <summary>
    /// 初始化已注册认证方式
    /// </summary>
    /// <param name="pluginId">认证方式插件标识</param>
    /// <param name="displayName">显示名</param>
    /// <param name="supportsChallenge">是否支持跳转式认证</param>
    /// <param name="supportsSetup">是否支持首次初始化，默认假</param>
    /// <exception cref="ArgumentException">插件标识或显示名为空或只含空白时抛出</exception>
    public FurionAuthenticationProvider(string pluginId, string displayName, bool supportsChallenge, bool supportsSetup = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        PluginId = pluginId;
        DisplayName = displayName;
        SupportsChallenge = supportsChallenge;
        SupportsSetup = supportsSetup;
    }

    /// <summary>
    /// 认证方式插件标识
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 显示名
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// 是否支持跳转式认证
    /// </summary>
    public bool SupportsChallenge { get; }

    /// <summary>
    /// 是否支持首次初始化
    /// </summary>
    public bool SupportsSetup { get; }
}
