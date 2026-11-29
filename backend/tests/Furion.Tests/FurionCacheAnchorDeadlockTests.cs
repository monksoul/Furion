// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Runtime;
using System.Diagnostics.Tracing;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 运行时事件监听器缓存锚点测试
/// </summary>
/// <remarks>
/// 监听器释放不持有运行时全局锁。
/// </remarks>
public sealed class FurionCacheAnchorDeadlockTests
{
    /// <summary>
    /// 验证监听器释放不在运行时全局锁内执行
    /// </summary>
    [Test]
    public async Task ListenerDispose_DoesNotRunUnderRuntimeGlobalLock()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var loadContext = new AssemblyLoadContext("listener-lock-probe", isCollectible: true);
        var listener = new LockProbeEventListener();
        try
        {
            var context = new FurionCacheEvictionContext("probe-plugin", typeof(LockProbeEventListener).Assembly, loadContext, services);

            new FurionEventListenerCacheAnchor().Evict(context);

            await Assert.That(listener.DisposedUnderRuntimeGlobalLock).IsFalse();
        }
        finally
        {
            listener.Dispose();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 记录释放时是否仍持有运行时全局监听器锁的探针监听器
    /// </summary>
    private sealed class LockProbeEventListener : EventListener
    {
        /// <summary>
        /// 释放时是否仍持有运行时全局监听器锁
        /// </summary>
        public bool DisposedUnderRuntimeGlobalLock { get; private set; }

        /// <inheritdoc />
        public override void Dispose()
        {
            var lockObject = typeof(EventListener)
                .GetProperty("EventListenersLock", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                ?.GetValue(null);
            if (lockObject is not null)
            {
                DisposedUnderRuntimeGlobalLock = Monitor.IsEntered(lockObject);
            }

            base.Dispose();
        }
    }
}
