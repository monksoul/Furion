// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 请求签名与互调验签的稳定错误码
/// </summary>
/// <remarks>
/// 错误码登记在错误码注册表，值只增不改。
/// </remarks>
internal static class FurionRequestErrorCodes
{
    /// <summary>
    /// 请求签名缺失
    /// </summary>
    public const string SignatureMissing = "request.signature_missing";

    /// <summary>
    /// 请求签名不匹配
    /// </summary>
    public const string SignatureInvalid = "request.signature_invalid";

    /// <summary>
    /// 请求签名重放
    /// </summary>
    public const string SignatureReplay = "request.signature_replay";

    /// <summary>
    /// 请求体超过验签上限
    /// </summary>
    public const string SignatureTooLarge = "request.signature_too_large";

    /// <summary>
    /// 签名所用令牌不是有效会话
    /// </summary>
    public const string SignatureUnauthenticated = "request.signature_unauthenticated";

    /// <summary>
    /// 互调验签头缺失
    /// </summary>
    public const string PluginCallMissing = "request.plugin_call_missing";

    /// <summary>
    /// 互调签名不匹配
    /// </summary>
    public const string PluginCallInvalid = "request.plugin_call_invalid";

    /// <summary>
    /// 互调重放
    /// </summary>
    public const string PluginCallReplay = "request.plugin_call_replay";

    /// <summary>
    /// 互调调用链超过深度上限
    /// </summary>
    public const string PluginCallDepthExceeded = "request.plugin_call_depth_exceeded";

    /// <summary>
    /// 互调请求体过大
    /// </summary>
    public const string PluginCallTooLarge = "request.plugin_call_too_large";

    /// <summary>
    /// 互调调用方被拒绝
    /// </summary>
    public const string PluginCallDenied = "request.plugin_call_denied";
}
