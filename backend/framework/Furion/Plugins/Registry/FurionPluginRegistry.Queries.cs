// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心的查询与状态投影分部
/// </summary>
internal sealed partial class FurionPluginRegistry
{
    /// <summary>
    /// 活跃根前端插件标识
    /// </summary>
    internal string? ActiveRootMountPluginId
    {
        get
        {
            lock (_sync)
            {
                return _activeRootMountPluginId;
            }
        }
    }

    /// <summary>
    /// 活跃根前端插件记录
    /// </summary>
    internal FurionPluginRecord? ActiveRootMountRecord
    {
        get
        {
            lock (_sync)
            {
                return ResolveMountRecord(_activeRootMountPluginId);
            }
        }
    }

    /// <inheritdoc />
    FurionPluginRecord? IFurionPluginRegistry.FindActiveRootMount() => ActiveRootMountRecord;

    /// <summary>
    /// 活跃管理控制台插件记录
    /// </summary>
    internal FurionPluginRecord? ActiveAdminMountRecord
    {
        get
        {
            lock (_sync)
            {
                return ResolveMountRecord(_activeAdminMountPluginId);
            }
        }
    }

    /// <summary>
    /// 按插件标识读取可挂载的插件记录
    /// </summary>
    /// <remarks>
    /// 调用方必须已持有记录锁。
    /// </remarks>
    /// <param name="pluginId">插件标识，空表示当前没有占位插件</param>
    /// <returns>插件记录，标识为空或查不到时为空</returns>
    private FurionPluginRecord? ResolveMountRecord(string? pluginId) =>
        pluginId is null
            ? null
            : _records.GetValueOrDefault(pluginId)
              ?? _developerPlugins.FirstOrDefault(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));

    /// <inheritdoc />
    FurionPluginRecord? IFurionPluginRegistry.FindActiveAdminMount() => ActiveAdminMountRecord;

    /// <inheritdoc />
    Task<bool> IFurionPluginRegistry.TryInstallBundledAsync(Stream package, CancellationToken cancellationToken)
        => TryInstallBundledAsync(package, cancellationToken);

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginRecord> Installed
    {
        get
        {
            lock (_sync)
            {
                return [.. _records.Values.OrderBy(record => record.InstalledAtUtc).ThenBy(record => record.PluginId, StringComparer.Ordinal)];
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginRecord> Running
    {
        get
        {
            lock (_sync)
            {
                return [.. _records.Values.Concat(_developerPlugins).OrderBy(record => record.InstalledAtUtc).ThenBy(record => record.PluginId, StringComparer.Ordinal)];
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public bool IsInstalled(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (pluginId == FurionDefaults.BrainId)
        {
            return true;
        }

        lock (_sync)
        {
            return _records.ContainsKey(pluginId);
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public FurionPluginRecord? Find(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            return _records.GetValueOrDefault(pluginId);
        }
    }

    /// <inheritdoc />
    public string GetPublicPrefix(string pluginId)
    {
        var record = FindActive(pluginId) ?? throw new FurionPluginNotFoundException(pluginId);
        return "/" + record.Manifest.GetPublicPrefixBody(_options.RoutePrefix);
    }

    /// <inheritdoc />
    public string GetFrontendPrefix(string pluginId)
    {
        var record = FindActive(pluginId) ?? throw new FurionPluginNotFoundException(pluginId);
        return "/" + record.Manifest.GetFrontendPrefixBody(_options.RoutePrefix);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginRecord? FindActive(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            return _records.GetValueOrDefault(pluginId) ?? _developerPlugins.FirstOrDefault(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public IReadOnlyList<string> FindDependents(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            return FurionPluginDependencyResolver.FindDependents(pluginId, [.. _records.Values.Concat(_developerPlugins)]);
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public bool IsActive(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (pluginId == FurionDefaults.BrainId)
        {
            return true;
        }

        if (_host.GetAssembly(pluginId) is not null)
        {
            return true;
        }

        if (_externalProcessHost?.IsRunning(pluginId) == true)
        {
            return true;
        }

        lock (_sync)
        {
            return _records.TryGetValue(pluginId, out var record) && record.Manifest.Shape is FurionPluginShape.Frontend && record.State is FurionPluginState.Enabled;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts
    {
        get
        {
            var restarts = _ledger.GetRestarts();
            var records = Snapshot();
            return [.. restarts.Where(entry => IsPendingRestartVisible(entry, records))];
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> PendingCleanup => _ledger.GetCleanups();

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginCleanupDeadLetter> AbandonedCleanups => [.. _ledger
        .GetAbandonedCleanups()
        .Select(static entry => new FurionPluginCleanupDeadLetter(entry.PluginId, entry.Attempts))];

    /// <summary>
    /// 判断待重启条目是否可见
    /// </summary>
    /// <remarks>
    /// 卸载与契约变更条目始终可见。
    /// 停用条目需插件仍处于停用状态，升级条目需存在安装记录。
    /// </remarks>
    /// <param name="entry">清单条目</param>
    /// <param name="records">当前已安装记录快照</param>
    /// <returns>可见返回真</returns>
    private static bool IsPendingRestartVisible(FurionPendingRestartInformation entry, IReadOnlyList<FurionPluginRecord> records)
    {
        return entry.Reason switch
        {
            FurionDefaults.PendingRestartReasonUnload or FurionDefaults.PendingRestartReasonContract => true,
            FurionDefaults.PendingRestartReasonDisable => records.Any(record =>
                string.Equals(record.PluginId, entry.PluginId, StringComparison.Ordinal) &&
                record.State is FurionPluginState.Disabled),
            _ => entry.Reason is FurionDefaults.PendingRestartReasonUpgrade && records.Any(record =>
                string.Equals(record.PluginId, entry.PluginId, StringComparison.Ordinal))
        };
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">消费方插件标识或提供者插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">消费方插件标识或提供者插件标识为空或只含空白时抛出</exception>
    public JsonElement? FindDependencyOptions(string consumerPluginId, string providerPluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerPluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerPluginId);
        var record = Find(consumerPluginId);
        return record?.Manifest.Dependencies.FirstOrDefault(dependency => dependency.Id == providerPluginId)?.Options;
    }

    /// <summary>
    /// 取插件记录快照
    /// </summary>
    /// <returns>插件记录快照</returns>
    private IReadOnlyList<FurionPluginRecord> Snapshot()
    {
        lock (_sync)
        {
            return [.. _records.Values];
        }
    }

    /// <summary>
    /// 取含开发来源的依赖解析快照
    /// </summary>
    /// <returns>托管记录与开发来源记录的合并快照</returns>
    private IReadOnlyList<FurionPluginRecord> DependencySnapshot()
    {
        lock (_sync)
        {
            return [.. _records.Values.Concat(_developerPlugins)];
        }
    }
}
