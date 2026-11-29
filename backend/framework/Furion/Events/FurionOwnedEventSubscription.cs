// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 带插件归属的事件订阅入口
/// </summary>
/// <remarks>
/// 只有进程内的事件总线会在插件卸载时自动清理订阅。
/// </remarks>
internal static class FurionOwnedEventSubscription
{
    /// <summary>
    /// 按归属标识订阅事件
    /// </summary>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="eventBus">事件总线</param>
    /// <param name="handler">事件处理器</param>
    /// <param name="pluginId">归属插件标识，空表示不绑定归属</param>
    /// <returns>取消订阅句柄</returns>
    /// <exception cref="NotSupportedException">总线实现不支持显式归属时抛出</exception>
    internal static IDisposable Subscribe<T>(IFurionEventBus eventBus, Func<T, CancellationToken, Task> handler, string? pluginId)
        => string.IsNullOrWhiteSpace(pluginId)
            ? eventBus.Subscribe(handler)
            : eventBus.Subscribe(handler, pluginId);
}
