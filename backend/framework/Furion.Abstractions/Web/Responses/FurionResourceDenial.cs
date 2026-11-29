// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Responses;

/// <summary>
/// 资源受限的结构化细节
/// </summary>
/// <remarks>
/// 挂到业务异常的 <see cref="FurionException.Details" /> 属性。
/// 宿主按 <see cref="StatusCode"/> 回写 400、403 或 409。
/// </remarks>
public sealed record FurionResourceDenial
{
    /// <summary>
    /// 初始化资源受限结构化细节
    /// </summary>
    /// <param name="field">受限字段名</param>
    /// <param name="statusCode">回写的 HTTP 状态码，只接受 400、403 与 409</param>
    /// <exception cref="ArgumentException">字段名为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">状态码不是 400、403、409 时抛出</exception>
    private FurionResourceDenial(string field, int statusCode)
    {
        if (string.IsNullOrWhiteSpace(field))
        {
            throw new ArgumentException("The field name must not be empty or whitespace.", nameof(field));
        }

        if (statusCode is not 400 and not 403 and not 409)
        {
            throw new ArgumentOutOfRangeException(nameof(statusCode), statusCode, "A resource denial must map to 400, 403 or 409.");
        }

        Field = field;
        StatusCode = statusCode;
    }

    /// <summary>
    /// 受限字段名
    /// </summary>
    public string Field { get; }

    /// <summary>
    /// 回写的 HTTP 状态码
    /// </summary>
    /// <remarks>
    /// 取值 400、403 或 409。
    /// </remarks>
    public int StatusCode { get; }

    /// <summary>
    /// 输入校验失败，回写 400
    /// </summary>
    /// <param name="field">未通过校验的字段名</param>
    /// <returns>校验失败细节</returns>
    /// <exception cref="ArgumentException">字段名为空或只含空白时抛出</exception>
    public static FurionResourceDenial Validation(string field) => new(field, 400);

    /// <summary>
    /// 资源冲突，回写 409
    /// </summary>
    /// <param name="field">冲突字段名</param>
    /// <returns>资源冲突细节</returns>
    /// <exception cref="ArgumentException">字段名为空或只含空白时抛出</exception>
    public static FurionResourceDenial Conflict(string field) => new(field, 409);

    /// <summary>
    /// 资源受限，回写 403
    /// </summary>
    /// <param name="field">受限字段名</param>
    /// <returns>资源受限细节</returns>
    /// <exception cref="ArgumentException">字段名为空或只含空白时抛出</exception>
    public static FurionResourceDenial Forbidden(string field) => new(field, 403);
}
