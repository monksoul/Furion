// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.TestSupport;

/// <summary>
/// 异常捕获工具
/// </summary>
/// <remarks>
/// 捕获被测代码抛出的异常并把异常实例交回用例，没有抛出时返回 null。
/// 与断言抛出不同，本工具不要求一定抛出，适合「允许成功也允许失败但两者都要断言」的场景。
/// </remarks>
public static class FurionExceptionCapture
{
    /// <summary>
    /// 执行异步委托并捕获异常
    /// </summary>
    /// <param name="action">被测异步委托</param>
    /// <returns>捕获到的异常，未抛出时为 null</returns>
    /// <exception cref="ArgumentNullException">action 为 null 时抛出</exception>
    public static async Task<Exception?> CaptureAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            await action().ConfigureAwait(false);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
