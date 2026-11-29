// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 问候事件处理器
/// </summary>
/// <remarks>
/// 实现 IFurionEventHandler 即被自动订阅，插件卸载时随之退订。
/// </remarks>
public sealed class DemoPingEventHandler : IFurionEventHandler<DemoPingEvent>
{
    /// <summary>
    /// 处理问候事件
    /// </summary>
    /// <param name="context">事件上下文，里面是事件负载</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>处理完成的任务</returns>
    public Task HandleAsync(FurionEventHandlerContext<DemoPingEvent> context, CancellationToken cancellationToken = default)
    {
        DemoState.TickPing();
        return Task.CompletedTask;
    }
}
