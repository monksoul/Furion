// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 运行时配置出错时抛出的异常
/// </summary>
/// <remarks>
/// 异常里带一个稳定错误码，调用方按错误码判断原因。
/// 错误码只由本类型的工厂方法产生，不接受调用方自拼。
/// </remarks>
public sealed class FurionConfigurationException : FurionException
{
    /// <summary>
    /// 配置键或节路径非法的错误码
    /// </summary>
    public const string InvalidKeyCode = "configuration.invalid_key";

    /// <summary>
    /// 配置请求体缺失或结构非法的错误码
    /// </summary>
    public const string InvalidRequestCode = "configuration.invalid_request";

    /// <summary>
    /// 运行时配置源未挂载的错误码
    /// </summary>
    public const string UnavailableCode = "configuration.unavailable";

    /// <summary>
    /// 受保护键运行时改写的错误码
    /// </summary>
    public const string ProtectedKeyCode = "configuration.protected_key";

    /// <summary>
    /// 创建运行时配置异常
    /// </summary>
    /// <param name="code">完整错误码</param>
    /// <param name="message">错误说明</param>
    /// <param name="inner">内部异常，可为空</param>
    private FurionConfigurationException(string code, string message, Exception? inner) : base(code, message, inner)
    {
    }

    /// <summary>
    /// 配置键或节路径形态非法
    /// </summary>
    /// <param name="message">错误说明</param>
    /// <param name="inner">内部异常，默认空</param>
    /// <returns>错误码为 configuration.invalid_key 的异常</returns>
    public static FurionConfigurationException InvalidKey(string message, Exception? inner = null) =>
        new(InvalidKeyCode, message, inner);

    /// <summary>
    /// 配置请求体缺失或结构非法
    /// </summary>
    /// <param name="message">错误说明</param>
    /// <param name="inner">内部异常，默认空</param>
    /// <returns>错误码为 configuration.invalid_request 的异常</returns>
    public static FurionConfigurationException InvalidRequest(string message, Exception? inner = null) =>
        new(InvalidRequestCode, message, inner);

    /// <summary>
    /// 运行时配置源没有挂载
    /// </summary>
    /// <param name="message">错误说明</param>
    /// <param name="inner">内部异常，默认空</param>
    /// <returns>错误码为 configuration.unavailable 的异常</returns>
    public static FurionConfigurationException Unavailable(string message, Exception? inner = null) =>
        new(UnavailableCode, message, inner);

    /// <summary>
    /// 受保护键不允许在运行时改写
    /// </summary>
    /// <param name="message">错误说明</param>
    /// <param name="inner">内部异常，默认空</param>
    /// <returns>错误码为 configuration.protected_key 的异常</returns>
    public static FurionConfigurationException ProtectedKey(string message, Exception? inner = null) =>
        new(ProtectedKeyCode, message, inner);
}
