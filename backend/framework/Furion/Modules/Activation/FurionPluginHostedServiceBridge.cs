// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Modules.Activation;

/// <summary>
/// 启停插件托管服务的桥接对象
/// </summary>
/// <remarks>
/// 插件容器里注册的托管服务由本桥统一启停。
/// 插件激活时按注册顺序启动，停用时逆序停止，停止超时只记日志。
/// 启动超时抛异常，错误码 <c>plugin.watchdog_timeout</c>。
/// </remarks>
internal sealed class FurionPluginHostedServiceBridge
{
    /// <summary>
    /// 插件注册的托管服务
    /// </summary>
    private readonly IHostedService[] _services;

    /// <summary>
    /// 归属插件标识
    /// </summary>
    private readonly string _pluginId;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 启动限时
    /// </summary>
    private readonly TimeSpan _startTimeout;

    /// <summary>
    /// 停止限时
    /// </summary>
    private readonly TimeSpan _stopTimeout;

    /// <summary>
    /// 每个托管服务的启停状态
    /// </summary>
    private readonly int[] _states;

    /// <summary>
    /// 状态同步锁
    /// </summary>
    private readonly Lock _stateSync = new();

    /// <summary>
    /// 未启动
    /// </summary>
    private const int ServiceStateIdle = 0;

    /// <summary>
    /// 启动中
    /// </summary>
    private const int ServiceStateStarting = 1;

    /// <summary>
    /// 已启动
    /// </summary>
    private const int ServiceStateStarted = 2;

    /// <summary>
    /// 已停止
    /// </summary>
    private const int ServiceStateStopped = 3;

    /// <summary>
    /// 初始化托管服务桥
    /// </summary>
    /// <param name="services">插件注册的托管服务</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时间提供器</param>
    /// <param name="startTimeout">启动限时</param>
    /// <param name="stopTimeout">停止限时</param>
    private FurionPluginHostedServiceBridge(IHostedService[] services, string pluginId, ILogger logger, TimeProvider timeProvider, TimeSpan startTimeout, TimeSpan stopTimeout)
    {
        _services = services;
        _states = new int[services.Length];
        Array.Fill(_states, ServiceStateIdle);
        _pluginId = pluginId;
        _logger = logger;
        _timeProvider = timeProvider;
        _startTimeout = startTimeout;
        _stopTimeout = stopTimeout;
    }

    /// <summary>
    /// 从插件容器创建托管服务桥
    /// </summary>
    /// <param name="pluginContainer">插件自有容器</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <param name="timeProvider">时间提供器</param>
    /// <param name="options">大脑配置</param>
    /// <returns>托管服务桥，未注册托管服务时服务为空</returns>
    /// <exception cref="ArgumentNullException">插件标识、容器、日志工厂、时间提供器或配置为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static FurionPluginHostedServiceBridge Create(
        IServiceProvider pluginContainer,
        string pluginId,
        ILoggerFactory loggerFactory,
        TimeProvider timeProvider,
        FurionOptions options)
    {
        ArgumentNullException.ThrowIfNull(pluginContainer);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(options);
        var services = pluginContainer.GetService<IEnumerable<IHostedService>>()?.ToArray() ?? [];
        var logger = loggerFactory.CreateLogger<FurionPluginHostedServiceBridge>();
        return new FurionPluginHostedServiceBridge(services, pluginId, logger, timeProvider, options.PluginHost.StartupTimeout, options.PluginHost.ShutdownTimeout);
    }

    /// <summary>
    /// 按顺序启动全部托管服务
    /// </summary>
    /// <remarks>
    /// 全部服务共用一次启动限时，超时即失败。
    /// 失败时停止已启动与启动中的服务并抛出。
    /// </remarks>
    /// <param name="cancellationToken">宿主取消令牌</param>
    /// <exception cref="FurionPluginOperationException">启动预算耗尽或托管服务启动超时时抛出</exception>
    /// <exception cref="Exception">托管服务启动抛出的异常原样抛出</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var deadline = _timeProvider.GetUtcNow() + _startTimeout;
        for (var index = 0; index < _services.Length; index++)
        {
            var remaining = deadline - _timeProvider.GetUtcNow();
            if (remaining <= TimeSpan.Zero)
            {
                await StopAsync().ConfigureAwait(false);
                throw FurionPluginOperationException.WatchdogTimeout(_pluginId, FurionDefaults.WatchdogStartupPhase, _startTimeout);
            }

            try
            {
                SetState(index, ServiceStateStarting);
                await RunStartAsync(index, remaining, cancellationToken).ConfigureAwait(false);
                SetState(index, ServiceStateStarted);
            }
            catch
            {
                await StopAsync().ConfigureAwait(false);
                throw;
            }
        }
    }

    /// <summary>
    /// 逆序停止已启动与启动中的托管服务
    /// </summary>
    /// <remarks>
    /// 全部服务共用一次停止限时，超时即不再等待。
    /// 单个服务停止超时或抛错只记日志，继续停止其余服务。
    /// 本桥只停止服务，实例释放交给插件自有容器。
    /// </remarks>
    public async Task StopAsync()
    {
        var deadline = _timeProvider.GetUtcNow() + _stopTimeout;
        for (var index = _services.Length - 1; index >= 0; index--)
        {
            if (!ShouldStop(index))
            {
                continue;
            }

            var remaining = deadline - _timeProvider.GetUtcNow();
            if (remaining <= TimeSpan.Zero)
            {
                _logger.LogWarning("Plugin {PluginId} hosted services exceeded the {Timeout}s shutdown budget; {Count} service(s) were left for the plugin container to release.", _pluginId, _stopTimeout.TotalSeconds, index + 1);
                break;
            }

            await StopServiceAsync(index, remaining).ConfigureAwait(false);
            SetState(index, ServiceStateStopped);
        }
    }

    /// <summary>
    /// 判断某个托管服务是否需要停止
    /// </summary>
    /// <param name="index">服务下标</param>
    /// <returns>启动中或已启动返回真</returns>
    private bool ShouldStop(int index)
    {
        lock (_stateSync)
        {
            return _states[index] is ServiceStateStarting or ServiceStateStarted;
        }
    }

    /// <summary>
    /// 设置某个托管服务的状态
    /// </summary>
    /// <param name="index">服务下标</param>
    /// <param name="state">目标状态</param>
    private void SetState(int index, int state)
    {
        lock (_stateSync)
        {
            _states[index] = state;
        }
    }

    /// <summary>
    /// 限时停止单个托管服务
    /// </summary>
    /// <param name="index">服务下标</param>
    /// <param name="timeout">本次停止可用限时</param>
    private async Task StopServiceAsync(int index, TimeSpan timeout)
    {
        try
        {
            await RunStopAsync(index, timeout).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Plugin {PluginId} hosted service at index {Index} did not stop in time; continue unloading.", _pluginId, index);
        }
    }

    /// <summary>
    /// 限时启动一个托管服务
    /// </summary>
    /// <param name="index">服务下标</param>
    /// <param name="timeout">本次启动可用限时</param>
    /// <param name="cancellationToken">宿主取消令牌</param>
    private Task RunStartAsync(int index, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return FurionPluginWatchdog.RunLifecycleAsync(
            ct => _services[index].StartAsync(ct),
            timeout, _pluginId, FurionDefaults.WatchdogStartupPhase, _logger, _timeProvider, cancellationToken);
    }

    /// <summary>
    /// 限时停止一个托管服务
    /// </summary>
    /// <param name="index">服务下标</param>
    /// <param name="timeout">本次停止可用限时</param>
    private Task RunStopAsync(int index, TimeSpan timeout)
    {
        return FurionPluginWatchdog.RunLifecycleAsync(
            ct => _services[index].StopAsync(ct),
            timeout, _pluginId, FurionDefaults.WatchdogShutdownPhase, _logger, _timeProvider, CancellationToken.None);
    }
}
