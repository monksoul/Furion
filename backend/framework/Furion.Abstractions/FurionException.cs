// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 框架与插件异常的公共基类
/// </summary>
/// <remarks>
/// 每个异常都带稳定错误码，调用方按错误码分支处理，不解析异常文本。
/// </remarks>
public abstract class FurionException : Exception
{
    /// <summary>
    /// 初始化异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常消息</param>
    /// <param name="innerException">内部异常，为空时不携带内层异常</param>
    /// <param name="sourcePluginId">抛出方插件标识，默认空表示由边界按端点或调用点补齐</param>
    /// <param name="details">结构化细节，为空时不附带细节</param>
    /// <exception cref="ArgumentNullException">错误码为 null 时抛出</exception>
    /// <exception cref="ArgumentException">错误码为空、只含空白或格式不符时抛出</exception>
    protected FurionException(string code, string message, Exception? innerException = null, string? sourcePluginId = null, object? details = null) : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        if (!IsValidCode(code))
        {
            throw new ArgumentException("The error code must use lowercase snake-case segments separated by dots, for example 'plugin.activation_failed'.", nameof(code));
        }

        Code = code;
        SourcePluginId = sourcePluginId;
        Details = details;
    }

    /// <summary>
    /// 稳定错误码
    /// </summary>
    /// <remarks>
    /// 大脑自身码为完整命名空间，如 <c>module.cycle</c>。
    /// 插件异常只写业务短码，客户端按 <c>{pluginId}.{短码}</c> 得到完整码。
    /// </remarks>
    public string Code { get; }

    /// <summary>
    /// 抛出方插件标识
    /// </summary>
    /// <remarks>
    /// 为空时大脑在 HTTP、后台、事件与生命周期边界按动作归属插件补齐。
    /// 部分异常另有自己的 <c>PluginId</c> 属性，语义不同勿混。
    /// </remarks>
    public string? SourcePluginId { get; }

    /// <summary>
    /// 结构化细节
    /// </summary>
    public object? Details { get; }

    /// <summary>
    /// 判断错误码是否符合小写蛇形分段格式
    /// </summary>
    /// <remarks>
    /// 每段以小写字母开头，后续只允许小写字母、数字与下划线。
    /// 段与段之间用一个点分隔，单段短码也允许。
    /// 总长不超过 256 字符。
    /// </remarks>
    /// <param name="code">待判断的错误码</param>
    /// <returns>符合格式返回真</returns>
    private static bool IsValidCode(string code)
    {
        if (code.Length > 256)
        {
            return false;
        }

        var segmentStart = true;
        foreach (var character in code)
        {
            if (character == '.')
            {
                if (segmentStart)
                {
                    return false;
                }

                segmentStart = true;
                continue;
            }

            if (segmentStart)
            {
                if (!char.IsAsciiLetterLower(character))
                {
                    return false;
                }

                segmentStart = false;
                continue;
            }

            if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character != '_')
            {
                return false;
            }
        }

        return !segmentStart;
    }
}
