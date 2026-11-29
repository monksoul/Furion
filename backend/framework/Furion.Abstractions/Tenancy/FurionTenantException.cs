// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 租户标识不合法时抛出的异常
/// </summary>
/// <remarks>
/// 错误码固定为 <c>tenant.invalid</c>。
/// 租户标识为空或只含空白抛 <see cref="ArgumentException" />，语法非法抛本异常。
/// </remarks>
public sealed class FurionTenantException : FurionException
{
    /// <summary>
    /// 租户标识非法错误码
    /// </summary>
    public const string InvalidCode = "tenant.invalid";

    /// <summary>
    /// 初始化租户异常
    /// </summary>
    /// <param name="message">异常说明文字</param>
    public FurionTenantException(string message) : base(InvalidCode, message)
    {
    }

    /// <summary>
    /// 初始化带内部异常的租户异常
    /// </summary>
    /// <param name="message">异常说明文字</param>
    /// <param name="innerException">引发本次失败的原始异常</param>
    public FurionTenantException(string message, Exception innerException) : base(InvalidCode, message, innerException)
    {
    }

    /// <summary>
    /// 创建租户标识非法的异常
    /// </summary>
    /// <remarks>
    /// 长度为 1 至 128 个字符。
    /// 只允许小写 ASCII 字母、数字、点、下划线、连字符。
    /// 不得以点开头或结尾，不得包含连续两点。
    /// </remarks>
    /// <param name="tenantId">非法的租户标识</param>
    /// <returns>租户异常实例</returns>
    public static FurionTenantException InvalidTenantId(string tenantId) => new($"Tenant identifier '{tenantId}' is invalid. A tenant identifier must be 1 to 128 characters long and may only contain ASCII letters, digits, '-', '_' and '.', must neither start nor end with '.' and must not contain '..'.");
}
