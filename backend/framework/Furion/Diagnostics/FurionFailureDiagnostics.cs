// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 把异常和内部异常拼成一行文本
/// </summary>
internal static class FurionFailureDiagnostics
{
    /// <summary>
    /// 拼装异常原因链
    /// </summary>
    /// <param name="exception">异常</param>
    /// <returns>原因链文本</returns>
    /// <exception cref="ArgumentNullException">异常为空时抛出</exception>
    internal static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var parts = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            parts.Add(current.Message);
        }

        return string.Join(" -> ", parts);
    }
}
