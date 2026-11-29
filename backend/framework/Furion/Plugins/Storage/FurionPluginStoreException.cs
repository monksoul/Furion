// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// 插件记录存储异常
/// </summary>
/// <remarks>
/// 记录文件损坏时抛出。
/// </remarks>
/// <param name="message">异常消息</param>
/// <param name="innerException">内部异常</param>
internal sealed class FurionPluginStoreException(string message, Exception innerException) : Exception(message, innerException)
{
    /// <summary>
    /// 稳定错误码，日志与告警按这个码归因
    /// </summary>
    internal const string ErrorCode = "plugin.store_unreadable";
}
