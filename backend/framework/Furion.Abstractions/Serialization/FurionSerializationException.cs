// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Serialization;

/// <summary>
/// 平台序列化异常
/// </summary>
/// <remarks>
/// 序列化和反序列化失败都抛本异常，错误码 <see cref="OperationFailedCode"/>。
/// </remarks>
public sealed class FurionSerializationException : FurionException
{
    /// <summary>
    /// 序列化失败的冻结错误码
    /// </summary>
    public const string OperationFailedCode = "serialization.operation_failed";

    /// <summary>
    /// 创建平台序列化异常
    /// </summary>
    /// <param name="message">异常消息</param>
    public FurionSerializationException(string message) : base(OperationFailedCode, message)
    {
    }

    /// <summary>
    /// 创建带内部异常的序列化异常
    /// </summary>
    /// <param name="message">异常消息</param>
    /// <param name="innerException">内部异常</param>
    public FurionSerializationException(string message, Exception innerException) : base(OperationFailedCode, message, innerException)
    {
    }
}
