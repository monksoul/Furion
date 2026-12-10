// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Registry;
using Furion.Web.Pipeline;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时宿主的自停用延迟释放
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 登记自停用请求结束后的延迟释放
    /// </summary>
    /// <remarks>
    /// 请求跟踪器或请求序号缺失时直接执行释放。
    /// 回调未执行时由兜底延迟执行。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="runtime">插件运行时快照</param>
    /// <param name="reason">退役缘由</param>
    /// <param name="tracker">请求跟踪器，空时直接执行释放</param>
    /// <param name="requestId">发起停用的请求序号，零表示未知</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="quarantinedProvider">被隔离的插件容器</param>
    private void ScheduleDeferredSelfRelease(FurionPluginRecord record, FurionPluginRuntime runtime,
        FurionDiscoveryRetireReason reason, FurionPluginRequestTracker? tracker, long requestId, ILogger logger,
        IServiceProvider? quarantinedProvider)
    {
        var state = new DeferredSelfReleaseState(record, runtime, reason, logger, quarantinedProvider);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Completion = completion;
        _deferredSelfReleases[record.PluginId] = completion;
        if (tracker is null || requestId == 0)
        {
            StartDeferredSelfRelease(state);
            return;
        }

        tracker.RegisterReleaseCallback(requestId, () => StartDeferredSelfRelease(state));
        _ = Task.Delay(s_deferredSelfReleaseFallback, _timeProvider).ContinueWith(
            _ =>
            {
                if (tracker.RemoveReleaseCallback(requestId))
                {
                    StartDeferredSelfRelease(state);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>
    /// 启动一次自停用延迟释放
    /// </summary>
    /// <remarks>
    /// 重复调用只有第一次生效。
    /// </remarks>
    /// <param name="state">延迟释放共享状态</param>
    private void StartDeferredSelfRelease(DeferredSelfReleaseState state)
    {
        if (Interlocked.Exchange(ref state.Started, 1) != 0)
        {
            return;
        }

        var runtime = Interlocked.Exchange(ref state.Runtime, null);
        if (runtime is null)
        {
            return;
        }

        var target = runtime;
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var quarantinedProvider = state.QuarantinedProvider;
                    state.QuarantinedProvider = null;
                    await CompleteDeferredSelfReleaseAsync(state.Record, target, state.Reason, state.Logger, quarantinedProvider);
                    target = null!;
                    _ = await FurionPluginUnloadCollection.CollectForFileReleaseAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    state.Logger.LogWarning(exception,
                        "Releasing plugin {PluginId} after its self-deactivation request finished failed unexpectedly; its load context stays until the host restarts.",
                        state.Record.PluginId);
                }
                finally
                {
                    state.QuarantinedProvider = null;
                    if (state.Completion is { } completion)
                    {
                        completion.TrySetResult();
                        _ = _deferredSelfReleases.TryRemove(
                            new KeyValuePair<string, TaskCompletionSource>(state.Record.PluginId, completion));
                    }
                }
            });
        }
    }

    /// <summary>
    /// 自停用请求结束后的释放与装载上下文卸载
    /// </summary>
    /// <remarks>
    /// 缓存驱逐未完成或释放抛错时保留装载上下文并登记待重启。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="runtime">插件运行时快照</param>
    /// <param name="reason">退役缘由</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="quarantinedProvider">被隔离的插件容器</param>
    private async Task CompleteDeferredSelfReleaseAsync(FurionPluginRecord record, FurionPluginRuntime runtime,
        FurionDiscoveryRetireReason reason, ILogger logger, IServiceProvider? quarantinedProvider)
    {
        var pluginId = record.PluginId;
        var pendingReason = reason == FurionDiscoveryRetireReason.Uninstalled
            ? FurionDefaults.PendingRestartReasonUnload
            : FurionDefaults.PendingRestartReasonDisable;
        var replaced = _runtimes.TryGetValue(pluginId, out var current) && !ReferenceEquals(current, runtime);
        try
        {
            var cacheEvictionIncomplete = false;
            if (_options.CacheEviction.Enabled)
            {
                var cacheEvictionBudget = _options.PluginHost.CacheEvictionBudget
                    ?? TimeSpan.FromTicks(Math.Max(_options.PluginHost.ShutdownTimeout.Ticks, s_cacheEvictionMinimumBudget.Ticks));
                try
                {
                    var eviction = await FurionCacheAnchorReleaser.EvictAllAsync(_services, runtime.Assembly, pluginId, logger,
                        _timeProvider, cacheEvictionBudget, _options.CacheEviction, CancellationToken.None);
                    cacheEvictionIncomplete = eviction.HasIncomplete;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "Evicting process-level caches of plugin {PluginId} after its self-deactivation request finished failed; the remaining cleanup continues.",
                        pluginId);
                }
            }

            await ReleaseRuntimeAsync(runtime, pluginId, logger, releaseDynamicServices: false);
            var dynamicServices = _services.GetService<FurionDynamicServiceRegistry>();
            if (quarantinedProvider is not null)
            {
                dynamicServices?.TryReleaseQuarantinedProvider(pluginId, quarantinedProvider);
                quarantinedProvider = null;
            }

            if (!replaced)
            {
                dynamicServices?.ReleaseRetiredProvidersOnly(pluginId);
                if (reason == FurionDiscoveryRetireReason.Uninstalled)
                {
                    FurionInvocationTimeoutQuarantine.Remove(pluginId);
                }
            }

            if (!replaced && cacheEvictionIncomplete)
            {
                _services.GetService<FurionPendingLedger>()
                    ?.RegisterRestart(pluginId, record.Manifest.Version, pendingReason);
                logger.LogWarning(
                    "Cache eviction of plugin {PluginId} did not finish after its self-deactivation request completed; the load context is kept and the plugin is marked restart-pending.",
                    pluginId);
                return;
            }

            runtime.LoadContext.Unload();
            logger.LogInformation(
                "Plugin {PluginId} self-deactivation finished after its request completed; its resources, entry and load context were released.",
                pluginId);
        }
        catch (Exception exception)
        {
            _services.GetService<FurionPendingLedger>()
                ?.RegisterRestart(pluginId, record.Manifest.Version, pendingReason);
            logger.LogWarning(exception,
                "Releasing plugin {PluginId} after its self-deactivation request finished failed; the load context is kept until the host restarts and the plugin is marked restart-pending.",
                pluginId);
        }
    }

    /// <summary>
    /// 自停用延迟释放的共享状态
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="runtime">插件运行时快照</param>
    /// <param name="reason">退役缘由</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="quarantinedProvider">被隔离的插件容器</param>
    private sealed class DeferredSelfReleaseState(FurionPluginRecord record, FurionPluginRuntime runtime,
        FurionDiscoveryRetireReason reason, ILogger logger, IServiceProvider? quarantinedProvider)
    {
        /// <summary>
        /// 插件记录
        /// </summary>
        public FurionPluginRecord Record { get; } = record;

        /// <summary>
        /// 插件运行时快照，启动释放后置空
        /// </summary>
        public FurionPluginRuntime? Runtime = runtime;

        /// <summary>
        /// 退役缘由
        /// </summary>
        public FurionDiscoveryRetireReason Reason { get; } = reason;

        /// <summary>
        /// 日志记录器
        /// </summary>
        public ILogger Logger { get; } = logger;

        /// <summary>
        /// 被隔离的插件容器
        /// </summary>
        public IServiceProvider? QuarantinedProvider { get; set; } = quarantinedProvider;

        /// <summary>
        /// 是否已启动释放
        /// </summary>
        public int Started;

        /// <summary>
        /// 延迟释放完成信号
        /// </summary>
        public TaskCompletionSource? Completion;
    }
}
