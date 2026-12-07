// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件禁用与卸载时释放运行时资源的入口
/// </summary>
/// <remarks>
/// 只释放进程内运行时资源，不删除安装目录与持久化数据。
/// </remarks>
internal static class FurionPluginReleasePath
{
    /// <summary>
    /// 订阅插件禁用与卸载事件
    /// </summary>
    /// <param name="eventBus">事件总线</param>
    /// <param name="release">按归属插件标识释放运行时资源的动作</param>
    /// <returns>取消两个订阅的句柄，可重复释放</returns>
    /// <exception cref="ArgumentNullException">事件总线或释放动作为空时抛出</exception>
    public static IDisposable Subscribe(IFurionEventBus eventBus, Func<string, CancellationToken, Task> release) => Subscribe(eventBus, FurionDefaults.BrainId, release);

    /// <summary>
    /// 按归属订阅插件禁用与卸载事件
    /// </summary>
    /// <param name="eventBus">事件总线</param>
    /// <param name="ownerPluginId">订阅归属插件标识，卸载时随归属成组清理</param>
    /// <param name="release">按归属插件标识释放运行时资源的动作</param>
    /// <returns>取消两个订阅的句柄，可重复释放</returns>
    /// <exception cref="ArgumentNullException">事件总线、归属插件标识或释放动作为空时抛出</exception>
    /// <exception cref="ArgumentException">归属插件标识为空或只含空白时抛出</exception>
    private static IDisposable Subscribe(IFurionEventBus eventBus, string ownerPluginId, Func<string, CancellationToken, Task> release)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerPluginId);
        ArgumentNullException.ThrowIfNull(release);
        var disabled = FurionOwnedEventSubscription.Subscribe<FurionPluginDisabledEvent>(eventBus, (e, cancellationToken) => release(e.PluginId, cancellationToken), ownerPluginId);
        var uninstalled = FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, (e, cancellationToken) => release(e.PluginId, cancellationToken), ownerPluginId);
        return new ReleaseSubscription(disabled, uninstalled);
    }

    /// <summary>
    /// 成对取消两个事件订阅
    /// </summary>
    /// <param name="disabled">禁用事件的订阅句柄</param>
    /// <param name="uninstalled">卸载事件的订阅句柄</param>
    private sealed class ReleaseSubscription(IDisposable disabled, IDisposable uninstalled) : IDisposable
    {
        /// <summary>
        /// 是否已取消
        /// </summary>
        private int _disposed;

        /// <summary>
        /// 取消两个订阅
        /// </summary>
        /// <remarks>
        /// 重复调用无副作用。
        /// </remarks>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            disabled.Dispose();
            uninstalled.Dispose();
        }
    }
}
