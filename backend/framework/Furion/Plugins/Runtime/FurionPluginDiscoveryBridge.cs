// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时与自动发现中枢之间的桥
/// </summary>
internal sealed class FurionPluginDiscoveryBridge
{
    /// <summary>
    /// 自动发现中枢
    /// </summary>
    private readonly FurionDiscoveryHub _hub;

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 按插件标识保存的登记状态
    /// </summary>
    private readonly ConcurrentDictionary<string, PluginRegistration> _registrations = new(StringComparer.Ordinal);

    /// <summary>
    /// 初始化发现桥
    /// </summary>
    /// <param name="hub">自动发现中枢</param>
    /// <param name="timeProvider">时间提供器</param>
    /// <exception cref="ArgumentNullException">中枢或时间提供器为空时抛出</exception>
    public FurionPluginDiscoveryBridge(FurionDiscoveryHub hub, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _hub = hub;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// 把插件程序集登记为发现来源
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="assembly">插件程序集</param>
    /// <returns>扫描类型数、装载条数、失败条数与装载耗时</returns>
    public async Task<(int Scanned, int Loaded, int Failed, TimeSpan Elapsed)> RegisterAsync(FurionPluginRecord record, Assembly assembly)
    {
        var pluginId = record.PluginId;
        PluginRegistration state;
        long ticket;
        while (true)
        {
            state = _registrations.GetOrAdd(pluginId, static _ => new PluginRegistration());
            lock (state.Sync)
            {
                if (!_registrations.TryGetValue(pluginId, out var live) || !ReferenceEquals(live, state))
                {
                    continue;
                }

                ticket = ++state.Version;
                state.InFlight++;
                break;
            }
        }

        FurionDiscoverySourceRegistration registration;
        try
        {
            registration = await _hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly(pluginId, assembly)).ConfigureAwait(false);
        }
        catch
        {
            FinishWithoutRegistration(pluginId, state);
            throw;
        }

        FurionDiscoverySourceRegistration? replaced = null;
        var accepted = false;
        lock (state.Sync)
        {
            state.InFlight--;
            accepted = ticket == state.Version;
            if (accepted)
            {
                replaced = state.Current;
                state.Current = registration;
            }

            if (state.Current is null && state.InFlight == 0)
            {
                _registrations.TryRemove(new KeyValuePair<string, PluginRegistration>(pluginId, state));
            }
        }

        replaced?.Release(FurionDiscoveryRetireReason.Retired);
        if (!accepted)
        {
            registration.Release(FurionDiscoveryRetireReason.Retired);
        }

        return (registration.Scanned, registration.Loaded, registration.Failed, registration.Elapsed);
    }

    /// <summary>
    /// 退役插件的发现来源
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">退役缘由</param>
    public void Retire(string pluginId, FurionDiscoveryRetireReason reason)
    {
        if (!_registrations.TryGetValue(pluginId, out var state))
        {
            return;
        }

        FurionDiscoverySourceRegistration? current;
        lock (state.Sync)
        {
            state.Version++;
            current = state.Current;
            state.Current = null;
            if (state.InFlight == 0)
            {
                _registrations.TryRemove(new KeyValuePair<string, PluginRegistration>(pluginId, state));
            }
        }

        current?.Release(reason);
    }

    /// <summary>
    /// 结束失败的登记并清理空状态
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="state">登记状态</param>
    private void FinishWithoutRegistration(string pluginId, PluginRegistration state)
    {
        lock (state.Sync)
        {
            state.InFlight--;
            if (state.Current is null && state.InFlight == 0)
            {
                _registrations.TryRemove(new KeyValuePair<string, PluginRegistration>(pluginId, state));
            }
        }
    }

    /// <summary>
    /// 写入原生应用部件与清单端点的发现观察记录
    /// </summary>
    /// <param name="discovery">发现观测存储</param>
    /// <param name="record">插件记录</param>
    /// <param name="assembly">插件程序集</param>
    /// <exception cref="ArgumentNullException">观测存储、插件记录或程序集为空时抛出</exception>
    public async Task RecordObservationsAsync(IFurionDiscoveryStore discovery, FurionPluginRecord record, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(discovery);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(assembly);
        var timestampUtc = _timeProvider.GetUtcNow();
        var assemblyName = assembly.GetName().Name!;
        await discovery.WriteAsync(new FurionDiscoveryRecord(record.PluginId, FurionDiscoveryFamilyNames.ApplicationPart, null, assemblyName, assemblyName, FurionDiscoveryDeclarationKind.Native, FurionDiscoveryStatus.Active, null, timestampUtc)).ConfigureAwait(false);
        foreach (var declaration in record.Manifest.Endpoints)
        {
            await discovery.WriteAsync(new FurionDiscoveryRecord(record.PluginId, FurionDiscoveryFamilyNames.Endpoint, null, declaration.Path, assemblyName, FurionDiscoveryDeclarationKind.Manifest, FurionDiscoveryStatus.Active, null, timestampUtc)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 单个插件的发现登记状态
    /// </summary>
    private sealed class PluginRegistration
    {
        /// <summary>
        /// 状态同步锁
        /// </summary>
        public Lock Sync { get; } = new();

        /// <summary>
        /// 登记序号，默认 0
        /// </summary>
        public long Version;

        /// <summary>
        /// 正在登记的任务数，默认 0
        /// </summary>
        public int InFlight;

        /// <summary>
        /// 当前生效的登记，默认空
        /// </summary>
        public FurionDiscoverySourceRegistration? Current;
    }
}
