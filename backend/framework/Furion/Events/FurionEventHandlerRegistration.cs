// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 事件处理器的登记句柄
/// </summary>
/// <remarks>
/// 一个处理器可订阅多个事件。
/// 释放时退订这个处理器的全部订阅。
/// 重复释放只生效一次。
/// </remarks>
/// <param name="subscriptions">事件订阅句柄清单</param>
internal sealed class FurionEventHandlerRegistration(IReadOnlyList<IDisposable> subscriptions) : IFurionDiscoveryLoadHandle
{
    /// <summary>
    /// 退订标志
    /// </summary>
    private int _released;

    /// <inheritdoc />
    public void Release(FurionDiscoveryRetireReason reason)
    {
        _ = reason;
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return;
        }

        foreach (var subscription in subscriptions)
        {
            subscription.Dispose();
        }
    }
}
