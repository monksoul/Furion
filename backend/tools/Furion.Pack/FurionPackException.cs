// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Pack;

/// <summary>
/// 打包异常
/// </summary>
/// <remarks>
/// 打包输入或输出非法、清单不合规、签名材料错误时抛出，异常消息为英文。
/// </remarks>
internal sealed class FurionPackException : Exception
{
    /// <summary>
    /// 构造打包异常
    /// </summary>
    /// <param name="message">英文异常消息</param>
    /// <param name="code">冻结错误码，默认空</param>
    public FurionPackException(string message, string? code = null)
        : base(message)
    {
        Code = code;
    }

    /// <summary>
    /// 构造带内部异常的打包异常
    /// </summary>
    /// <param name="message">英文异常消息</param>
    /// <param name="innerException">内部异常</param>
    /// <param name="code">冻结错误码，默认空</param>
    public FurionPackException(string message, Exception innerException, string? code = null)
        : base(message, innerException)
    {
        Code = code;
    }

    /// <summary>
    /// 冻结错误码
    /// </summary>
    /// <remarks>
    /// 没有对应冻结码时为空。
    /// </remarks>
    public string? Code { get; }
}
