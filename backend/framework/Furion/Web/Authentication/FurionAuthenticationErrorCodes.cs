// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 认证入口使用的稳定错误码
/// </summary>
/// <remarks>
/// 错误码只增不改。
/// </remarks>
internal static class FurionAuthenticationErrorCodes
{
    /// <summary>
    /// 认证方式不存在或不支持跳转
    /// </summary>
    public const string ProviderNotFound = "authentication.provider_not_found";

    /// <summary>
    /// 凭据无效
    /// </summary>
    public const string InvalidCredentials = "authentication.invalid_credentials";

    /// <summary>
    /// 认证方式内部出错
    /// </summary>
    public const string ProviderFaulted = "authentication.provider_faulted";

    /// <summary>
    /// 未登录
    /// </summary>
    public const string NotAuthenticated = "authentication.not_authenticated";

    /// <summary>
    /// 令牌吊销面缺失
    /// </summary>
    public const string RevokerMissing = "authentication.revoker_missing";

    /// <summary>
    /// 令牌签发面缺失
    /// </summary>
    public const string IssuerMissing = "authentication.issuer_missing";

    /// <summary>
    /// 请求体非法
    /// </summary>
    public const string InvalidRequest = "authentication.invalid_request";

    /// <summary>
    /// 令牌无效
    /// </summary>
    public const string InvalidToken = "authentication.invalid_token";

    /// <summary>
    /// 防伪状态非法
    /// </summary>
    public const string StateInvalid = "authentication.state_invalid";

    /// <summary>
    /// 登录完成码无效、过期、重放或提供方不匹配
    /// </summary>
    public const string ExchangeInvalid = "authentication.exchange_invalid";

    /// <summary>
    /// 外部登录跳转不可用
    /// </summary>
    public const string ChallengeUnavailable = "authentication.external_login_unavailable";

    /// <summary>
    /// 认证守门服务缺失
    /// </summary>
    public const string GateMissing = "authentication.gate_missing";

    /// <summary>
    /// 认证守门服务超时
    /// </summary>
    public const string GateTimeout = "authentication.gate_timeout";

    /// <summary>
    /// 认证守门服务内部出错
    /// </summary>
    public const string GateFaulted = "authentication.gate_faulted";

    /// <summary>
    /// 已认证但缺少端点要求的权限
    /// </summary>
    public const string Forbidden = "authentication.forbidden";
}
