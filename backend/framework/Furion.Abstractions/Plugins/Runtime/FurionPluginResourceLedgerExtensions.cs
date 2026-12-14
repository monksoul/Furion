// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件资源台账的订阅登记扩展
/// </summary>
/// <remarks>
/// 登记的订阅由插件资源台账在停用或卸载时释放。
/// 提前释放返回句柄会取消登记并释放订阅。
/// </remarks>
public static class FurionPluginResourceLedgerExtensions
{
    /// <summary>
    /// 登记选项变更监听
    /// </summary>
    /// <typeparam name="T">选项类型</typeparam>
    /// <param name="monitor">选项监视器</param>
    /// <param name="resources">插件资源台账</param>
    /// <param name="listener">选项变更回调</param>
    /// <returns>变更监听句柄</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    /// <exception cref="ObjectDisposedException">资源台账已开始释放时抛出</exception>
    public static IDisposable OnChange<T>(this IOptionsMonitor<T> monitor,
        IFurionPluginResourceLedger resources,
        Action<T, string?> listener)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(listener);
        return Track(resources, monitor.OnChange(listener)!);
    }

    /// <summary>
    /// 登记配置重载监听
    /// </summary>
    /// <param name="configuration">配置</param>
    /// <param name="resources">插件资源台账</param>
    /// <param name="listener">配置重载回调</param>
    /// <returns>重载监听句柄</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    /// <exception cref="ObjectDisposedException">资源台账已开始释放时抛出</exception>
    public static IDisposable OnChange(this IConfiguration configuration,
        IFurionPluginResourceLedger resources,
        Action<IConfiguration> listener)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(listener);
        return Track(resources,
            ChangeToken.OnChange(configuration.GetReloadToken, () => listener(configuration)));
    }

    /// <summary>
    /// 把订阅包装为可取消登记的句柄
    /// </summary>
    /// <param name="resources">插件资源台账</param>
    /// <param name="subscription">底层订阅</param>
    /// <returns>登记后的句柄</returns>
    private static IDisposable Track(IFurionPluginResourceLedger resources, IDisposable subscription)
    {
        var tracked = new TrackedSubscription(resources, subscription);
        try
        {
            resources.Register(tracked);
            return tracked;
        }
        catch
        {
            ((IDisposable)tracked).Dispose();
            throw;
        }
    }

    /// <summary>
    /// 已登记到资源台账的订阅句柄
    /// </summary>
    /// <param name="resources">插件资源台账</param>
    /// <param name="subscription">底层订阅</param>
    private sealed class TrackedSubscription(IFurionPluginResourceLedger resources, IDisposable subscription) : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        private int _disposed;

        /// <inheritdoc />
        void IDisposable.Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            resources.Unregister(this);
            subscription.Dispose();
        }
    }
}
