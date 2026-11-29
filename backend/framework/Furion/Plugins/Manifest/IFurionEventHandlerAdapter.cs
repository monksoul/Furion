// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest;

/// <summary>
/// 把事件处理器实例换成事件总线要的委托
/// </summary>
internal interface IFurionEventHandlerAdapter
{
    /// <summary>
    /// 创建事件总线使用的委托
    /// </summary>
    /// <returns>接收事件负载与取消令牌的委托</returns>
    Delegate CreateHandler();
}
