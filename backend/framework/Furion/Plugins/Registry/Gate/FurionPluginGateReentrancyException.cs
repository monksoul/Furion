// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心变更门控重入异常
/// </summary>
/// <remarks>
/// 当前流程已持有变更门控或从插件代码调用时抛出。
/// 错误码固定，见 <see cref="ReentrantCode" />。
/// </remarks>
/// <param name="message">异常描述</param>
internal sealed class FurionPluginGateReentrancyException(string message) : FurionException(ReentrantCode, message)
{
    /// <summary>
    /// 稳定错误码
    /// </summary>
    internal const string ReentrantCode = "plugin.administration_reentrant";
}
