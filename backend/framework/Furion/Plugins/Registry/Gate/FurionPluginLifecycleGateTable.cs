// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 按插件串行生命周期操作的门闩表
/// </summary>
/// <remarks>
/// 调用方归还且插件已无运行时条目后移除门闩，反复装卸不会积累门闩。
/// </remarks>
internal sealed class FurionPluginLifecycleGateTable
{
    /// <summary>
    /// 插件是否仍有运行时条目
    /// </summary>
    private readonly Func<string, bool> _hasRuntime;

    /// <summary>
    /// 门闩表同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 按插件标识保存的门闩
    /// </summary>
    private readonly Dictionary<string, FurionPluginLifecycleGateState> _gates = new(StringComparer.Ordinal);

    /// <summary>
    /// 初始化生命周期门闩表
    /// </summary>
    /// <param name="hasRuntime">插件是否仍有运行时条目</param>
    /// <exception cref="ArgumentNullException">回调为空时抛出</exception>
    public FurionPluginLifecycleGateTable(Func<string, bool> hasRuntime)
    {
        ArgumentNullException.ThrowIfNull(hasRuntime);
        _hasRuntime = hasRuntime;
    }

    /// <summary>
    /// 当前门闩数量
    /// </summary>
    internal int Count
    {
        get
        {
            lock (_sync)
            {
                return _gates.Count;
            }
        }
    }

    /// <summary>
    /// 取得插件门闩并登记一次使用
    /// </summary>
    /// <remarks>
    /// 取得后必须释放租约，否则门闩不会被移除。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>门闩租约，释放租约时归还这次使用</returns>
    public FurionPluginLifecycleGateLease Acquire(string pluginId)
    {
        lock (_sync)
        {
            if (!_gates.TryGetValue(pluginId, out var state))
            {
                state = new FurionPluginLifecycleGateState();
                _gates.Add(pluginId, state);
            }

            state.Handles++;
            return new FurionPluginLifecycleGateLease(this, pluginId, state);
        }
    }

    /// <summary>
    /// 归还一次使用并在空闲时移除门闩
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="state">门闩状态</param>
    private void Release(string pluginId, FurionPluginLifecycleGateState state)
    {
        lock (_sync)
        {
            state.Handles--;
            if (state.Handles == 0 && !_hasRuntime(pluginId))
            {
                _gates.Remove(pluginId);
            }
        }
    }

    /// <summary>
    /// 插件生命周期门闩租约
    /// </summary>
    /// <remarks>
    /// 同一插件的激活与卸载串行执行。
    /// </remarks>
    internal sealed class FurionPluginLifecycleGateLease : IDisposable
    {
        /// <summary>
        /// 门闩表
        /// </summary>
        private readonly FurionPluginLifecycleGateTable _owner;

        /// <summary>
        /// 插件标识
        /// </summary>
        private readonly string _pluginId;

        /// <summary>
        /// 门闩状态
        /// </summary>
        private readonly FurionPluginLifecycleGateState _state;

        /// <summary>
        /// 是否已释放
        /// </summary>
        private int _disposed;

        /// <summary>
        /// 初始化门闩租约
        /// </summary>
        /// <param name="owner">门闩表</param>
        /// <param name="pluginId">插件标识</param>
        /// <param name="state">门闩状态</param>
        public FurionPluginLifecycleGateLease(FurionPluginLifecycleGateTable owner, string pluginId,
            FurionPluginLifecycleGateState state)
        {
            _owner = owner;
            _pluginId = pluginId;
            _state = state;
        }

        /// <summary>
        /// 插件串行信号量
        /// </summary>
        public SemaphoreSlim Signal => _state.Signal;

        /// <summary>
        /// 归还这次使用
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _owner.Release(_pluginId, _state);
        }
    }

    /// <summary>
    /// 单个插件的门闩状态
    /// </summary>
    internal sealed class FurionPluginLifecycleGateState
    {
        /// <summary>
        /// 串行信号量，默认 1 个许可
        /// </summary>
        public SemaphoreSlim Signal { get; } = new(1, 1);

        /// <summary>
        /// 当前使用方数量
        /// </summary>
        public int Handles { get; set; }
    }
}
