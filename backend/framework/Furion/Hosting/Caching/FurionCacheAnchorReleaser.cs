// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using static Furion.Hosting.Caching.FurionCacheReflection;

namespace Furion.Hosting.Caching;

/// <summary>
/// 调用缓存锚点清理插件缓存
/// </summary>
/// <remarks>
/// 锚点是插件卸载时清理一类缓存的对象。
/// 单个锚点挂死、抛错或取不到清理目标时只计入失败数，不阻断其余锚点与卸载流程。
/// 被停用的规则计入跳过数。
/// </remarks>
internal static class FurionCacheAnchorReleaser
{
    /// <summary>
    /// 拼接失败原因，超出部分只报数量
    /// </summary>
    /// <param name="reasons">全部原因</param>
    /// <param name="skip">跳过前面已由别的锚点登记的原因数</param>
    /// <param name="maxShown">最多展示条数，默认 5</param>
    /// <returns>可直接写进日志的原因串</returns>
    internal static string FormatEvictionReasons(IReadOnlyList<string> reasons, int skip, int maxShown = 5)
    {
        var count = reasons.Count - skip;
        if (count <= 0)
        {
            return string.Empty;
        }

        var shown = string.Join(", ", reasons.Skip(skip).Take(maxShown));
        return count > maxShown ? $"{shown}; and {count - maxShown} more" : shown;
    }

    /// <summary>
    /// 释放全部锚点中归属指定插件的缓存条目
    /// </summary>
    /// <remarks>
    /// 全部锚点共用同一个释放预算，单个锚点挂死只消耗自己那一份。
    /// 失败表示缓存可能仍引用插件类型，程序集可能留到进程重启。
    /// 被规则表停用的锚点不消耗预算，只计入跳过数。
    /// </remarks>
    /// <param name="services">宿主服务提供器</param>
    /// <param name="pluginAssembly">插件入口程序集</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时间提供器</param>
    /// <param name="timeout">全部锚点共用的释放预算</param>
    /// <param name="evictionOptions">缓存驱逐选项，提供逐条关闭的规则名</param>
    /// <param name="cancellationToken">卸载取消令牌</param>
    /// <returns>锚点释放统计结果</returns>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static async Task<FurionCacheEvictionResult> EvictAllAsync(IServiceProvider services, Assembly pluginAssembly, string pluginId, ILogger logger, TimeProvider timeProvider, TimeSpan timeout, FurionCacheEvictionOptions evictionOptions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(pluginAssembly);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(evictionOptions);

        var runtimeAudit = services.GetService<FurionCacheEvictionRuntimeAudit>() ?? FurionCacheEvictionRuntimeAudit.Default;
        runtimeAudit.ReportOutOfRangeOnce(logger);
        FurionCacheReflectionTargets.ReportOnce(logger);

        var loadContext = AssemblyLoadContext.GetLoadContext(pluginAssembly);
        if (loadContext is null)
        {
            return new FurionCacheEvictionResult(0, 0);
        }

        var statuses = FurionCacheEvictionRules.Evaluate(
            runtimeAudit.RuntimeVersion,
            static target => FindTypeByName(target) is not null,
            [.. evictionOptions.DisabledRules]);
        var statusByAnchor = new Dictionary<Type, FurionCacheEvictionRuleStatus>(statuses.Count);
        foreach (var status in statuses)
        {
            statusByAnchor[status.AnchorType] = status;
            if (status.Enabled)
            {
                continue;
            }

            if (string.Equals(status.Reason, FurionCacheEvictionRules.RuntimeOutOfRangeReason, StringComparison.Ordinal))
            {
                logger.LogDebug(
                    "Cache eviction rule {Rule} is not applied ({Reason}); the startup runtime-range audit already reported the process-wide warning. RuleSetVersion={RuleSetVersion}.",
                    status.Name,
                    status.Reason,
                    FurionCacheEvictionRules.RuleSetVersion);
                continue;
            }

            logger.LogWarning(
                "Cache eviction rule {Rule} is not applied ({Reason}); plugin assemblies pinned by that rule are reported as restart-pending. RuleSetVersion={RuleSetVersion}.",
                status.Name,
                status.Reason,
                FurionCacheEvictionRules.RuleSetVersion);
        }

        var context = new FurionCacheEvictionContext(pluginId, pluginAssembly, loadContext, services);
        var anchors = services.GetServices<IFurionCacheAnchor>().ToArray();
        var deadline = timeProvider.GetUtcNow().Add(timeout);
        var succeeded = 0;
        var failed = 0;
        var skipped = 0;
        var incomplete = false;
        logger.LogDebug("Cache eviction of plugin {PluginId} started with {AnchorCount} anchor(s) and a budget of {Timeout}. RuleSetVersion={RuleSetVersion}.", pluginId, anchors.Length, timeout, FurionCacheEvictionRules.RuleSetVersion);
        for (var index = 0; index < anchors.Length; index++)
        {
            var current = anchors[index];
            if (statusByAnchor.TryGetValue(current.GetType(), out var status) && !status.Enabled)
            {
                skipped++;
                FurionMetrics.CacheAnchorSkipped.Add(1);
                continue;
            }

            if (status is null)
            {
                logger.LogWarning("Cache anchor {AnchorType} has no eviction rule and runs unguarded; add a rule before shipping it.", current.GetType().FullName);
            }

            var remaining = deadline - timeProvider.GetUtcNow();
            if (remaining <= TimeSpan.Zero)
            {
                var notRun = anchors.Length - index;
                failed += notRun;
                logger.LogWarning("The cache eviction budget of {Timeout} was exhausted before {Count} anchor(s) of plugin {PluginId} ran; the removed plugin assembly may stay referenced until the process restarts.", timeout, notRun, pluginId);
                break;
            }

            var slice = TimeSpan.FromTicks(Math.Max(1, remaining.Ticks / (anchors.Length - index)));
            var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase, slice, logger, timeProvider, CancellationToken: cancellationToken);
            var missingBefore = context.MissingTargets.Count;
            var failuresBefore = context.Failures.Count;
            logger.LogDebug("Running cache anchor {AnchorType} for plugin {PluginId}.", current.GetType().FullName, pluginId);
            var outcome = await FurionPluginWatchdog.GuardAsync(_ =>
            {
                current.Evict(context);
                return Task.CompletedTask;
            }, call).ConfigureAwait(false);
            if (!outcome.Succeeded)
            {
                failed++;
                FurionMetrics.CacheAnchorFailed.Add(1);
                if (outcome.Status == FurionPluginGuardStatus.TimedOut)
                {
                    incomplete = true;
                }

                logger.LogWarning("Cache anchor {AnchorType} of plugin {PluginId} did not complete within {Timeout}; the removed plugin assembly may stay referenced until the process restarts.", current.GetType().FullName, pluginId, slice);
                continue;
            }

            var reportedFailures = context.Failures.Count - failuresBefore;
            if (reportedFailures > 0)
            {
                failed++;
                FurionMetrics.CacheAnchorFailed.Add(1);
                logger.LogWarning("Cache anchor {AnchorType} reported {FailureCount} failure(s) for plugin {PluginId}: {Reasons}; the removed plugin assembly may stay referenced until the process restarts.", current.GetType().FullName, reportedFailures, pluginId, FormatEvictionReasons(context.Failures, failuresBefore));
                continue;
            }

            var missing = context.MissingTargets.Count - missingBefore;
            if (missing > 0)
            {
                failed++;
                FurionMetrics.CacheAnchorFailed.Add(1);
                logger.LogWarning("Cache anchor {AnchorType} could not resolve {MissingCount} required eviction target(s) of plugin {PluginId}: {Targets}; the removed plugin assembly may stay referenced until the process restarts.", current.GetType().FullName, missing, pluginId, FormatEvictionReasons(context.MissingTargets, missingBefore));
                continue;
            }

            succeeded++;
            FurionMetrics.CacheAnchorSucceeded.Add(1);
            logger.LogDebug("Cache anchor {AnchorType} of plugin {PluginId} completed.", current.GetType().FullName, pluginId);
        }

        logger.LogDebug("Cache eviction of plugin {PluginId} finished: {Succeeded} succeeded, {Failed} failed, {Skipped} skipped.", pluginId, succeeded, failed, skipped);
        return new FurionCacheEvictionResult(succeeded, failed, skipped, incomplete);
    }
}
