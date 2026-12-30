// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Web.Frontend;

/// <summary>
/// 卸载插件时清理指向前端插件的脚本配置
/// </summary>
/// <remarks>
/// 只清理目标插件标识等于被卸载插件的脚本条目。
/// 清理失败只记日志不抛出，不阻断插件卸载。
/// </remarks>
internal sealed class FurionFrontendScriptReleaser
{
    /// <summary>
    /// 前端脚本注入管理面
    /// </summary>
    private readonly IFurionFrontendScriptAdministration _administration;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionFrontendScriptReleaser> _logger;

    /// <summary>
    /// 初始化脚本配置清理器
    /// </summary>
    /// <param name="eventBus">事件总线</param>
    /// <param name="administration">前端脚本注入管理面</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">事件总线、管理面或日志记录器为空时抛出</exception>
    public FurionFrontendScriptReleaser(IFurionEventBus eventBus, IFurionFrontendScriptAdministration administration,
        ILogger<FurionFrontendScriptReleaser> logger)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(administration);
        ArgumentNullException.ThrowIfNull(logger);
        _administration = administration;
        _logger = logger;
        FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, (e, cancellationToken) => ReleaseAsync(e.PluginId, cancellationToken), FurionDefaults.BrainId);
    }

    /// <summary>
    /// 移除指向被卸载插件的脚本条目
    /// </summary>
    /// <param name="pluginId">被卸载插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ReleaseAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (!_administration.IsAvailable)
        {
            return;
        }

        try
        {
            var scripts = await _administration.ReadAsync(cancellationToken).ConfigureAwait(false);
            var remaining = scripts
                .Where(script => !string.Equals(script.TargetPluginId, pluginId, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (remaining.Length == scripts.Count)
            {
                return;
            }

            _ = await _administration.ReplaceAsync(remaining, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Removing frontend script configuration targeting plugin {PluginId} failed; the remaining script entries were kept.", pluginId);
        }
    }
}
