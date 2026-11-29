// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 处理中请求的登记句柄
/// </summary>
/// <remarks>
/// 注销请求时必须传本句柄，否则这个请求一直算在途。
/// 插件停用时这个请求被取消，正在等这个请求的工作随之停止。
/// </remarks>
/// <param name="Id">请求序号</param>
/// <param name="Entry">登记条目</param>
internal sealed record FurionPluginRequestIdentity(long Id, FurionPluginRequestEntry Entry)
{
    /// <summary>
    /// 请求取消信号源
    /// </summary>
    internal CancellationTokenSource Cancellation => Entry.Cancellation;

    /// <summary>
    /// 是否长连接请求
    /// </summary>
    internal bool LongLived => Entry.LongLived;
}
