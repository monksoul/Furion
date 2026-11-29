// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件调用异常
/// </summary>
/// <remarks>
/// 调用自身、响应体超限或目标插件返回非成功状态码时抛出。
/// 异常带冻结错误码，调用方按码判断原因。
/// </remarks>
public sealed class FurionPluginCallException : FurionException
{
    /// <summary>
    /// 插件调用自身端点的冻结错误码
    /// </summary>
    public const string SelfCallCode = "plugin_call.self_call";

    /// <summary>
    /// 远端响应体超限的冻结错误码
    /// </summary>
    public const string ResponseTooLargeCode = "plugin_call.response_too_large";

    /// <summary>
    /// 远端返回非成功状态码的冻结错误码
    /// </summary>
    public const string RemoteFailedCode = "plugin_call.remote_failed";

    /// <summary>
    /// 初始化插件调用异常
    /// </summary>
    /// <param name="code">冻结错误码</param>
    /// <param name="message">异常消息</param>
    private FurionPluginCallException(string code, string message) : base(code, message)
    {
    }

    /// <summary>
    /// 目标插件标识
    /// </summary>
    /// <remarks>
    /// 仅远端返回非成功状态码时携带，其余情况为空。
    /// </remarks>
    public string? TargetPluginId { get; private set; }

    /// <summary>
    /// 目标插件返回的 HTTP 状态码
    /// </summary>
    /// <remarks>
    /// 仅远端返回非成功状态码时携带，其余情况为空。
    /// </remarks>
    public int? HttpStatusCode { get; private set; }

    /// <summary>
    /// 创建插件调用自身的异常
    /// </summary>
    /// <remarks>
    /// 调用自身时请求不会发出。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>新的插件调用异常</returns>
    public static FurionPluginCallException SelfCall(string pluginId) => new(SelfCallCode, $"Plugin '{pluginId}' cannot call its own endpoints through the interop client.");

    /// <summary>
    /// 创建响应体超过上限的异常
    /// </summary>
    /// <param name="maxBytes">响应体字节上限</param>
    /// <returns>新的插件调用异常</returns>
    public static FurionPluginCallException ResponseTooLarge(long maxBytes) => new(ResponseTooLargeCode, $"The interop call response body exceeds the configured limit of {maxBytes} bytes.");

    /// <summary>
    /// 创建目标插件返回非成功状态码的异常
    /// </summary>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <param name="message">可读错误消息</param>
    /// <returns>新的插件调用异常</returns>
    public static FurionPluginCallException RemoteFailure(string targetPluginId, int statusCode, string message)
    {
        var exception = new FurionPluginCallException(RemoteFailedCode, $"The call to plugin '{targetPluginId}' returned HTTP {statusCode}: {message}")
        {
            TargetPluginId = targetPluginId,
            HttpStatusCode = statusCode
        };
        return exception;
    }
}
