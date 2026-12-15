// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时的释放与失败回滚
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 尽力释放激活失败实例的托管资源与入口实例
    /// </summary>
    /// <remarks>
    /// 任一步失败只记日志，不向外抛。
    /// </remarks>
    /// <param name="runtime">插件运行时</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    private async Task ReleaseFailedAsync(FurionPluginRuntime runtime, string pluginId, ILogger logger)
    {
        try
        {
            await runtime.Resources.DisposeAllAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Disposing the resource ledger of plugin {PluginId} after a failed activation did not complete; the release continues.", pluginId);
        }

        try
        {
            await DisposeModulesAsync(runtime, pluginId, logger);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Disposing modules of plugin {PluginId} after a failed activation did not complete; the release continues.", pluginId);
        }

        try
        {
            await DisposePluginInstanceAsync(runtime.Instance, pluginId, logger, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Disposing the entry of plugin {PluginId} after a failed activation did not complete; the release continues.", pluginId);
        }

        DisposeModuleLoggerFactory(runtime, pluginId, logger);
    }

    /// <summary>
    /// 释放模块装配期间使用的插件本地日志工厂
    /// </summary>
    /// <remarks>
    /// 模块与入口释放后调用，失败只记日志。
    /// </remarks>
    /// <param name="runtime">插件运行时</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    private static void DisposeModuleLoggerFactory(FurionPluginRuntime runtime, string pluginId, ILogger logger)
    {
        if (runtime.ModuleLoggerFactory is not IDisposable factory)
        {
            return;
        }

        try
        {
            factory.Dispose();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Disposing the plugin-local logger factory of plugin {PluginId} after release did not complete.",
                pluginId);
        }
    }

    /// <summary>
    /// 逆序释放插件模块实例
    /// </summary>
    /// <remarks>
    /// 单个模块释放超时或抛错只记警告，其余模块照常释放。
    /// 未绑定模块时不做任何事。
    /// </remarks>
    /// <param name="runtime">插件运行时</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    private async Task DisposeModulesAsync(FurionPluginRuntime runtime, string pluginId, ILogger logger)
    {
        var modules = runtime.Modules;
        if (modules.Count == 0)
        {
            return;
        }

        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase, _options.PluginHost.ShutdownTimeout, logger, _timeProvider, CancellationToken: CancellationToken.None);
        for (var index = modules.Count - 1; index >= 0; index--)
        {
            try
            {
                await FurionPluginWatchdog.DisposeResourceAsync(modules[index], call).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Disposing module {ModuleType} of plugin {PluginId} failed; the remaining modules are still released.", modules[index].GetType().FullName, pluginId);
            }
        }
    }

    /// <summary>
    /// 停止启动失败的插件入口
    /// </summary>
    /// <remarks>
    /// 停止有超时上限，取消以外的失败只记日志，不阻断回滚。
    /// </remarks>
    /// <param name="runtime">插件运行时</param>
    /// <param name="record">插件记录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    private async Task StopFailedStartAsync(FurionPluginRuntime runtime, FurionPluginRecord record, string pluginId, ILogger logger)
    {
        try
        {
            var context = CreateContext(record, runtime);
            await FurionPluginWatchdog.RunLifecycleAsync(ct => runtime.StopAsync(context, ct), _options.PluginHost.ShutdownTimeout, pluginId, FurionDefaults.WatchdogShutdownPhase, logger, _timeProvider, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Stopping the entry of plugin {PluginId} after a failed activation did not complete; the release continues.", pluginId);
        }
    }

    /// <summary>
    /// 重建全局接口面并释放已卸载插件的接口描述
    /// </summary>
    /// <remarks>
    /// 停用只让缓存失效，卸载与动态产物退役立刻重建。
    /// </remarks>
    /// <param name="logger">日志记录器</param>
    /// <param name="reason">退役缘由</param>
    /// <param name="mvcRefreshNotified">移除应用部件时是否已通知 MVC 刷新，默认假</param>
    private void RefreshApplicationApiSurface(ILogger logger, FurionDiscoveryRetireReason reason, bool mvcRefreshNotified = false)
    {
        try
        {
            var apiSurface = _services.GetService<IApiDescriptionGroupCollectionProvider>();
            var clearedApiDescriptionCache = FurionApiSurfaceRefreshPolicy.TryInvalidateApiDescriptionCache(_services);
            if (!mvcRefreshNotified && !clearedApiDescriptionCache)
            {
                _services.GetService<FurionActionDescriptorChangeProvider>()?.Notify();
            }

            if (FurionApiSurfaceRefreshPolicy.NeedsEagerRebuild(reason) && apiSurface is not null)
            {
                _ = apiSurface.ApiDescriptionGroups;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Rebuilding the global API surface after a plugin removal failed; it self-heals on the next document request.");
        }
    }

    /// <summary>
    /// 有界等待插件处理中请求退出
    /// </summary>
    /// <remarks>
    /// 请求退出后才能释放容器与实例，等待上限 2 秒，超时返回假。
    /// 长连接不计入排空等待。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="tracker">请求跟踪器</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>全部请求已退出返回真</returns>
    private async Task<bool> WaitForInFlightRequestsAsync(string pluginId, FurionPluginRequestTracker tracker, ILogger logger)
    {
        if (tracker.ActiveCount(pluginId) == 0)
        {
            return true;
        }

        try
        {
            await tracker.WaitForDrainAsync(pluginId).WaitAsync(s_inFlightDrainGrace, _timeProvider).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            logger.LogWarning("Plugin {PluginId} still has {Count} in-flight request(s) after {Grace}; it is marked restart-pending.", pluginId, tracker.ActiveCount(pluginId), s_inFlightDrainGrace);
            return false;
        }
    }

    /// <summary>
    /// 断开插件打开的长连接
    /// </summary>
    /// <remarks>
    /// 停用与升级开始时调用，SSE、SignalR 与 WebSocket 连接当场断开。
    /// 客户端在断开后自行重连。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    private void DisconnectLongLivedRequests(string pluginId, ILogger logger)
    {
        if (_services.GetService<FurionPluginRequestTracker>() is not { } tracker)
        {
            return;
        }

        SafelyRetire(() =>
        {
            using var exemption = TryExemptCurrentRequest(tracker, pluginId, out _);
            var disconnected = tracker.CancelLongLived(pluginId);
            if (disconnected > 0)
            {
                logger.LogInformation("Disconnected {Count} long-lived connection(s) of plugin {PluginId}; clients reconnect on their own.", disconnected, pluginId);
            }
        }, logger, pluginId, "disconnect long-lived connections");
    }

    /// <summary>
    /// 执行一步撤销清理，失败只记日志
    /// </summary>
    /// <param name="cleanup">清理动作</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="step">清理步骤名</param>
    private static void SafelyRetire(Action cleanup, ILogger logger, string pluginId, string step)
    {
        try
        {
            cleanup();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Plugin {PluginId} cleanup step {Step} failed; continuing.", pluginId, step);
        }
    }

    /// <summary>
    /// 异步执行一步清理
    /// </summary>
    /// <remarks>
    /// 单步失败只记警告，不中断其余回收步骤。
    /// </remarks>
    /// <param name="cleanup">清理动作</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="step">步骤名</param>
    private static async Task SafelyRetireAsync(Func<Task> cleanup, ILogger logger, string pluginId, string step)
    {
        try
        {
            await cleanup().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Plugin {PluginId} cleanup step {Step} failed; continuing.", pluginId, step);
        }
    }

    /// <summary>
    /// 订阅装载上下文回收诊断
    /// </summary>
    /// <remarks>
    /// 回调不持有上下文，不阻止回收。
    /// </remarks>
    /// <param name="loadContext">装载上下文</param>
    /// <param name="pluginId">插件标识</param>
    private void WireUnloadDiagnostic(AssemblyLoadContext loadContext, string pluginId)
    {
        var logger = _loggerFactory.CreateLogger(FurionLogCategories.ForPlugin(pluginId));
        loadContext.Unloading += OnUnloading;
        void OnUnloading(AssemblyLoadContext context)
        {
            context.Unloading -= OnUnloading;
            logger.LogDebug("Plugin {PluginId} load context unload requested; reclamation is confirmed separately.", pluginId);
        }
    }
}
