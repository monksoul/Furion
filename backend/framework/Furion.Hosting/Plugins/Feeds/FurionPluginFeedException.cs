// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包源操作异常
/// </summary>
/// <remarks>
/// 源配置非法、源不可达、协议错误或包不可用时抛出。
/// 错误码见 <see cref="FurionDefaults" /> 的 plugin.feed 系列常量。
/// </remarks>
public sealed class FurionPluginFeedException : FurionException
{
    /// <summary>
    /// 初始化异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常消息</param>
    /// <param name="innerException">内部异常，默认空</param>
    public FurionPluginFeedException(string code, string message, Exception? innerException = null)
        : base(code, message, innerException)
    {
    }
}
