// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 后台任务的故障观测
/// </summary>
/// <remarks>
/// 失败时写一条错误日志。
/// 记日志失败时不再向外抛出。
/// </remarks>
internal static class FurionBackgroundTask
{
    /// <summary>
    /// 观测不等待的后台任务，失败时记录日志
    /// </summary>
    /// <param name="task">后台任务</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="operation">操作短名，日志里标明来源</param>
    /// <param name="pluginId">归属插件标识，默认空</param>
    /// <exception cref="ArgumentNullException">任务或日志记录器为空时抛出</exception>
    /// <exception cref="ArgumentException">操作短名为空或只含空白时抛出</exception>
    public static void Observe(Task task, ILogger logger, string operation, string? pluginId = null)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        _ = task.ContinueWith(
            static (faulted, state) =>
            {
                var (stateLogger, stateOperation, statePluginId) = ((ILogger Logger, string Operation, string? PluginId))state!;
                try
                {
                    var exception = faulted.Exception is { InnerExceptions.Count: 1 } aggregate
                        ? aggregate.InnerExceptions[0]
                        : faulted.Exception;
                    stateLogger.LogError(
                        exception,
                        "Background task faulted without an awaiter (operation={Operation}, plugin={PluginId}).",
                        stateOperation,
                        statePluginId ?? string.Empty);
                }
                catch (Exception)
                {
                }
            },
            (logger, operation, pluginId),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
