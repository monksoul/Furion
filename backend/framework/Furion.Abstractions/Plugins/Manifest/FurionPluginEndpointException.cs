// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件端点异常
/// </summary>
/// <remarks>
/// 清单声明非法、处理器解析失败或请求体超限时抛出。
/// </remarks>
public sealed class FurionPluginEndpointException : FurionException
{
    /// <summary>
    /// 端点处理器失败的冻结错误码
    /// </summary>
    public const string OperationFailedCode = "endpoint.operation_failed";

    /// <summary>
    /// 端点请求体超限的冻结错误码
    /// </summary>
    public const string BodyTooLargeCode = "endpoint.body_too_large";

    /// <summary>
    /// 初始化插件端点异常
    /// </summary>
    /// <remarks>
    /// 错误码固定为 <see cref="OperationFailedCode" />。
    /// </remarks>
    /// <param name="message">异常消息</param>
    public FurionPluginEndpointException(string message) : base(OperationFailedCode, message)
    {
    }

    /// <summary>
    /// 初始化带内部异常的插件端点异常
    /// </summary>
    /// <remarks>
    /// 错误码固定为 <see cref="OperationFailedCode" />。
    /// </remarks>
    /// <param name="message">异常消息</param>
    /// <param name="innerException">内部异常</param>
    public FurionPluginEndpointException(string message, Exception innerException) : base(OperationFailedCode, message, innerException)
    {
    }

    /// <summary>
    /// 初始化带稳定错误码的插件端点异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常消息</param>
    private FurionPluginEndpointException(string code, string message) : base(code, message)
    {
    }

    /// <summary>
    /// 创建请求体超过上限的插件端点异常
    /// </summary>
    /// <param name="maxBytes">请求体最大字节数</param>
    /// <returns>插件端点异常</returns>
    public static FurionPluginEndpointException BodyTooLarge(long maxBytes) => new(BodyTooLargeCode, $"The endpoint call request body exceeds the configured limit of {maxBytes} bytes.");
}
