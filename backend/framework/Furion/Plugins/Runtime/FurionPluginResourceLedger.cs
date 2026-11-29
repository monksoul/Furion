// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件资源清单
/// </summary>
/// <remarks>
/// 存放依赖注入容器管不到、生命周期跟随插件的可释放对象，卸载时逆序释放。
/// 单个资源释放失败或超时只记日志，不中断释放。
/// 释放开始后不再接收登记，由调用方自行释放。
/// </remarks>
internal sealed class FurionPluginResourceLedger : IFurionPluginResourceLedger
{
    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 全部资源共用的释放限时
    /// </summary>
    private readonly TimeSpan _disposeTimeout;

    /// <summary>
    /// 归属插件标识
    /// </summary>
    private readonly string _pluginId;

    /// <summary>
    /// 时间提供器，释放限时与看门狗计时
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 登记资源
    /// </summary>
    private readonly List<object> _resources = [];

    /// <summary>
    /// 登记与释放同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 是否已开始释放
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// 初始化资源集合
    /// </summary>
    /// <param name="logger">日志记录器</param>
    /// <param name="disposeTimeout">全部资源共用的释放限时</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="timeProvider">时间提供器，释放限时与看门狗计时用的时钟</param>
    /// <exception cref="ArgumentNullException">日志记录器、时间提供器或插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">释放限时非正数时抛出</exception>
    public FurionPluginResourceLedger(ILogger logger, TimeSpan disposeTimeout, string pluginId, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(disposeTimeout, TimeSpan.Zero);

        _logger = logger;
        _disposeTimeout = disposeTimeout;
        _pluginId = pluginId;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public bool Register(object? resource)
    {
        switch (resource)
        {
            case IAsyncDisposable asyncDisposable:
                AddResource(asyncDisposable);
                return true;
            case IDisposable disposable:
                AddResource(disposable);
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public bool Unregister(object? resource)
    {
        if (resource is null)
        {
            return false;
        }

        lock (_sync)
        {
            var index = _resources.FindIndex(item => ReferenceEquals(item, resource));
            if (index < 0)
            {
                return false;
            }

            _resources.RemoveAt(index);
            return true;
        }
    }

    /// <summary>
    /// 逆序释放全部登记资源
    /// </summary>
    /// <remarks>
    /// 全部资源共用一份释放限时，预算用完时跳过剩余资源。
    /// 单个资源超时或报错只记日志，继续释放下一个，不阻塞卸载。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    public async ValueTask DisposeAllAsync(CancellationToken cancellationToken = default)
    {
        object[] snapshot;
        lock (_sync)
        {
            _disposed = true;
            snapshot = [.. _resources];
            _resources.Clear();
        }

        var started = _timeProvider.GetTimestamp();
        for (var index = snapshot.Length - 1; index >= 0; index--)
        {
            var remaining = _disposeTimeout - _timeProvider.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                LogSkippedResources(snapshot, index);
                break;
            }

            var call = new FurionPluginGuardCall(_pluginId, FurionDefaults.WatchdogDisposePhase, remaining, _logger, _timeProvider, CancellationToken: cancellationToken);
            await FurionPluginWatchdog.DisposeResourceAsync(snapshot[index], call);
        }
    }

    /// <summary>
    /// 告警列出预算耗尽后跳过的资源类型
    /// </summary>
    /// <param name="snapshot">释放快照</param>
    /// <param name="lastIndex">跳过资源的最大下标</param>
    private void LogSkippedResources(object[] snapshot, int lastIndex)
    {
        var types = new List<string>(lastIndex + 1);
        for (var index = lastIndex; index >= 0; index--)
        {
            var typeName = snapshot[index].GetType().FullName ?? snapshot[index].GetType().Name;
            if (!types.Contains(typeName))
            {
                types.Add(typeName);
            }
        }

        _logger.LogWarning(
            "The shared dispose budget of plugin {PluginId} was exhausted; {Count} registered resource(s) were skipped without a dispose attempt: {ResourceTypes}. They stay undisposed until the caller releases them explicitly.",
            _pluginId,
            lastIndex + 1,
            string.Join(", ", types));
    }

    /// <summary>
    /// 登记一个可释放资源
    /// </summary>
    /// <remarks>
    /// 释放已开始时拒绝登记并抛出异常，由调用方自行释放。
    /// 同一对象重复登记只保留一份，按引用匹配。
    /// </remarks>
    /// <param name="resource">可释放资源</param>
    /// <exception cref="ObjectDisposedException">资源登记处已开始或已完成释放时抛出</exception>
    private void AddResource(object resource)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(
                    nameof(FurionPluginResourceLedger),
                    $"The resource ledger of plugin '{_pluginId}' is already releasing or released; the caller keeps ownership of the resource.");
            }

            if (_resources.FindIndex(item => ReferenceEquals(item, resource)) < 0)
            {
                _resources.Add(resource);
            }
        }
    }
}
