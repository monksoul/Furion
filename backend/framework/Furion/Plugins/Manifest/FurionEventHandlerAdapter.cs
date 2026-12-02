// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest;

/// <summary>
/// 单个事件类型的处理适配器
/// </summary>
/// <typeparam name="TEvent">事件类型</typeparam>
/// <param name="handler">插件提供的事件处理器</param>
internal sealed class FurionEventHandlerAdapter<TEvent>(IFurionEventHandler<TEvent> handler) : IFurionEventHandlerAdapter
{
    /// <summary>
    /// 创建事件总线使用的委托
    /// </summary>
    /// <returns>接收事件负载与取消令牌的委托</returns>
    public Delegate CreateHandler() =>
        new Func<TEvent, CancellationToken, Task>(Forward);

    /// <summary>
    /// 把事件负载转发给插件处理器
    /// </summary>
    /// <param name="payload">事件负载</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task Forward(TEvent payload, CancellationToken cancellationToken) => handler.HandleAsync(new FurionEventHandlerContext<TEvent>(payload), cancellationToken);
}
