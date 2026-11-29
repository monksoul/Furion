// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Configuration;

/// <summary>
/// 插件配置节清理器
/// </summary>
/// <remarks>
/// 插件卸载、禁用、启动失败或进程意外退出后清空插件配置节。
/// 清理失败只写日志不抛出，不阻断插件生命周期。
/// 运行时配置源未挂载时不做处理。
/// </remarks>
internal sealed class FurionConfigurationReleaser
{
    /// <summary>
    /// 运行时配置写入面
    /// </summary>
    private readonly IFurionConfigurationWriter _writer;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionConfigurationReleaser> _logger;

    /// <summary>
    /// 初始化插件配置节清理器
    /// </summary>
    /// <param name="eventBus">事件总线</param>
    /// <param name="writer">运行时配置写入面</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">事件总线、写入面或日志记录器为空时抛出</exception>
    public FurionConfigurationReleaser(IFurionEventBus eventBus, IFurionConfigurationWriter writer, ILogger<FurionConfigurationReleaser> logger)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(logger);
        _writer = writer;
        _logger = logger;
        FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, (e, cancellationToken) => ReleaseAsync(e.PluginId, cancellationToken), FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginDisabledEvent>(eventBus, (e, cancellationToken) => ReleaseAsync(e.PluginId, cancellationToken), FurionDefaults.BrainId);
        FurionOwnedEventSubscription.Subscribe<FurionPluginFailedEvent>(eventBus, (e, cancellationToken) => ReleaseAsync(e.PluginId, cancellationToken), FurionDefaults.BrainId);
    }

    /// <summary>
    /// 清空插件配置节
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ReleaseAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (!_writer.IsAvailable)
        {
            return;
        }

        try
        {
            await _writer.RemoveSectionAsync(FurionDefaults.PluginsConfigurationSectionPrefix + pluginId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove configuration section of plugin {PluginId}.", pluginId);
        }
    }
}
