// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 已激活认证方式的登记信息
/// </summary>
/// <param name="PluginId">认证方式插件标识</param>
/// <param name="DisplayName">显示名</param>
/// <param name="SupportsChallenge">是否支持跳转式认证</param>
/// <param name="SupportsSetup">是否支持首次初始化</param>
/// <param name="LoginRequestTypeReference">登录请求体类型的弱引用，空表示任意 JSON</param>
/// <param name="TokenAuthorityPluginId">令牌签发域插件标识</param>
internal sealed record FurionAuthenticationProviderRegistration(string PluginId, string DisplayName, bool SupportsChallenge, bool SupportsSetup, WeakReference<Type>? LoginRequestTypeReference, string TokenAuthorityPluginId)
{
    /// <summary>
    /// 登录请求体类型，空表示任意 JSON
    /// </summary>
    public Type? LoginRequestType =>
        LoginRequestTypeReference is { } reference && reference.TryGetTarget(out var loginRequestType)
            ? loginRequestType
            : null;
}
