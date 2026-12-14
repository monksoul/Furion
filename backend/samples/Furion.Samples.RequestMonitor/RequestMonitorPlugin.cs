// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Scope;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;

namespace Furion.Samples.RequestMonitor;

/// <summary>
/// 请求观测插件入口
/// </summary>
/// <remarks>
/// 启动时订阅宿主请求活动源，停止时退订。
/// 观测记录只进插件自己的存储，随插件容器释放。
/// </remarks>
public sealed class RequestMonitorPlugin : IFurionPlugin
{
    /// <summary>
    /// 请求观测监听器
    /// </summary>
    private ActivityListener? _listener;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件上下文为空时抛出</exception>
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_listener is null)
        {
            _listener = RequestTrafficListener.Create(context.Services.GetRequiredService<RequestTrafficStore>());
            ActivitySource.AddActivityListener(_listener);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        _listener?.Dispose();
        _listener = null;
        return Task.CompletedTask;
    }
}
