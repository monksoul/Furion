// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 事件处理器的约定
/// </summary>
/// <remarks>
/// 实现本接口就会被自动订阅，实例由原生依赖注入构造，每个事件类型各订阅一次。
/// 自动订阅范围是插件入口程序集内实现本接口的类型，卸载或禁用时自动退订。
/// 不需要自动订阅时改用 <see cref="IFurionEventBus" /> 的 <c>Subscribe</c> 手动订阅。
/// </remarks>
/// <typeparam name="TEvent">能处理的事件类型</typeparam>
public interface IFurionEventHandler<TEvent>
{
    /// <summary>
    /// 处理事件
    /// </summary>
    /// <param name="context">事件处理上下文，里面是事件负载</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task HandleAsync(FurionEventHandlerContext<TEvent> context, CancellationToken cancellationToken = default);
}
