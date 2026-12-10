// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Hosting.Caching;
using Furion.Modules.Activation;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Scope.Events;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Hosting;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 进程内插件装载、启动、停止与卸载的宿主
/// </summary>
/// <remarks>
/// 安装插件不需要重启宿主。
/// 卸载时单步清理失败只记日志，不阻断后续清理。
/// 缓存驱逐不完整时插件登记为待重启。
/// </remarks>
internal sealed partial class FurionPluginRuntimeHost : IFurionPluginHost
{
    /// <summary>
    /// 停用插件时等待在飞请求退出的上限
    /// </summary>
    private static readonly TimeSpan s_inFlightDrainGrace = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 缓存锚点释放预算的下限
    /// </summary>
    /// <remarks>
    /// 未配置缓存驱逐预算时，实际预算取停机超时与下限中的较大值。
    /// </remarks>
    private static readonly TimeSpan s_cacheEvictionMinimumBudget = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 已装载的插件运行时
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionPluginRuntime> _runtimes = [];

    /// <summary>
    /// 启动期推迟卸载、已登记待重启的插件
    /// </summary>
    /// <remarks>
    /// 隔离期内拒绝激活，等宿主重启清空。
    /// </remarks>
    private readonly ConcurrentDictionary<string, byte> _quarantined = new(StringComparer.Ordinal);

    /// <summary>
    /// 最近一次激活失败的装载上下文弱引用
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionPluginActivationFailure> _failedActivations = [];

    /// <summary>
    /// 按插件串行激活与卸载的生命周期门闩表
    /// </summary>
    private readonly FurionPluginLifecycleGateTable _lifecycleGates;

    /// <summary>
    /// 生命周期门等待上限
    /// </summary>
    internal TimeSpan LifecycleGateWaitTimeout { get; set; }

    /// <summary>
    /// 生命周期门闩数量
    /// </summary>
    internal int LifecycleGateCount => _lifecycleGates.Count;

    /// <summary>
    /// 暂停注册中心变更门的委托
    /// </summary>
    private Func<CancellationToken, ValueTask<IAsyncDisposable>>? _pauseChangeGate;

    /// <summary>
    /// 插件托管服务桥
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionPluginHostedServiceBridge> _hostedBridges =
        new(StringComparer.Ordinal);

    /// <summary>
    /// 服务提供器
    /// </summary>
    private readonly IServiceProvider _services;

    /// <summary>
    /// 跨插件服务解析器
    /// </summary>
    private readonly FurionCrossPluginResolver _crossPluginResolver;

    /// <summary>
    /// 事件总线
    /// </summary>
    private readonly IFurionEventBus _eventBus;

    /// <summary>
    /// 插件面提供器
    /// </summary>
    private readonly IFurionPluginIdentityProvider _identityProvider;

    /// <summary>
    /// 日志工厂
    /// </summary>
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 自动发现桥
    /// </summary>
    private readonly FurionPluginDiscoveryBridge _discoveryBridge;

    /// <summary>
    /// 初始化插件运行时宿主
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="crossPluginResolver">跨插件服务解析器</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="identityProvider">插件面提供器</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <param name="options">大脑配置</param>
    /// <param name="hub">自动发现中枢</param>
    /// <param name="timeProvider">时钟，默认空时使用系统时钟</param>
    /// <exception cref="ArgumentNullException">任一必填入参为空时抛出</exception>
    public FurionPluginRuntimeHost(IServiceProvider services, FurionCrossPluginResolver crossPluginResolver,
        IFurionEventBus eventBus, IFurionPluginIdentityProvider identityProvider, ILoggerFactory loggerFactory,
        FurionOptions options, FurionDiscoveryHub hub, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(crossPluginResolver);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(identityProvider);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hub);
        _services = services;
        _crossPluginResolver = crossPluginResolver;
        _eventBus = eventBus;
        _identityProvider = identityProvider;
        _loggerFactory = loggerFactory;
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _lifecycleGates = new FurionPluginLifecycleGateTable(pluginId => _runtimes.ContainsKey(pluginId));
        LifecycleGateWaitTimeout = options.PluginHost.ShutdownTimeout + FurionDefaults.DeactivationGateWaitMargin;
        _discoveryBridge = new FurionPluginDiscoveryBridge(hub, _timeProvider);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">暂停变更门的委托为空时抛出</exception>
    public void SetChangeGatePause(Func<CancellationToken, ValueTask<IAsyncDisposable>> pauseChangeGate)
    {
        ArgumentNullException.ThrowIfNull(pauseChangeGate);
        _pauseChangeGate = pauseChangeGate;
    }

    /// <inheritdoc />
    public Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken) =>
        ActivateCoreAsync(record, cancellationToken);

    /// <inheritdoc />
    public Task ActivateDeveloperAsync(FurionPluginRecord record, CancellationToken cancellationToken) =>
        ActivateCoreAsync(record, cancellationToken);

    /// <summary>
    /// 装载并启动插件
    /// </summary>
    /// <remarks>
    /// 失败时撤销已做的登记。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">插件记录为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件处于隔离期时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task ActivateCoreAsync(FurionPluginRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        var pluginId = record.PluginId;
        using var lifecycleGate = _lifecycleGates.Acquire(pluginId);
        await lifecycleGate.Signal.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_quarantined.ContainsKey(pluginId))
            {
                throw FurionPluginOperationException.ActivationQuarantined(pluginId);
            }

            if (_runtimes.ContainsKey(pluginId))
            {
                return;
            }

            try
            {
                await FurionAmbientPluginContext
                    .RunAsync(pluginId, () => ActivateInnerAsync(record, pluginId, cancellationToken))
                    .ConfigureAwait(false);
            }
            catch (FurionPluginActivationAttemptException activationAttempt)
            {
                if (activationAttempt.InnerException is OperationCanceledException)
                {
                    _ = _failedActivations.TryRemove(pluginId, out _);
                    ExceptionDispatchInfo.Throw(activationAttempt.InnerException);
                }

                _failedActivations[pluginId] = new FurionPluginActivationFailure(activationAttempt.LoadContextReference,
                    activationAttempt.UnloadDeferred);
                if (activationAttempt.UnloadDeferred)
                {
                    QuarantineAfterTimeout(record);
                }

                ExceptionDispatchInfo.Throw(activationAttempt.InnerException!);
            }
        }
        finally
        {
            lifecycleGate.Signal.Release();
        }
    }

    /// <summary>
    /// 报告不会生效的宿主面服务登记
    /// </summary>
    /// <remarks>
    /// 插件自身程序集发起的宿主面服务登记只记警告日志与事件。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assembly">插件入口程序集</param>
    /// <param name="buffer">插件服务集合</param>
    /// <param name="startIndex">插件模块登记起始下标</param>
    /// <param name="logger">插件日志记录器</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ReportIgnoredHostSurfaceRegistrationsAsync(string pluginId, Assembly assembly,
        ServiceCollection buffer, int startIndex, ILogger logger, CancellationToken cancellationToken)
    {
        const int listLimit = 16;
        var ignored = FurionHostSurfaceBoundary.CollectIgnoredRegistrations(buffer, startIndex, listLimit, assembly);
        if (ignored.Count == 0)
        {
            return;
        }

        var total = CountIgnoredHostSurfaceRegistrations(buffer, startIndex, assembly);
        logger.LogWarning(
            "Plugin '{PluginId}' registered {Count} host pipeline {ServiceNoun} that cannot take effect because the host root container owns the surface:\n{ServiceTypes}\n      ErrorCode={Code}.",
            pluginId,
            total,
            total == 1 ? "service" : "services",
            FurionHostSurfaceBoundary.FormatIgnoredRegistrationList(ignored, total),
            FurionDefaults.PluginHostSurfaceRegistrationIgnoredCode);
        await _eventBus
            .PublishAsync(new FurionPluginHostSurfaceIgnoredEvent(pluginId, ignored, total), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 统计不会生效的宿主面服务登记次数
    /// </summary>
    /// <param name="buffer">插件服务集合</param>
    /// <param name="startIndex">插件模块登记起始下标</param>
    /// <param name="assembly">插件入口程序集</param>
    /// <returns>命中的登记次数</returns>
    private static int CountIgnoredHostSurfaceRegistrations(ServiceCollection buffer, int startIndex, Assembly assembly)
    {
        var count = 0;
        for (var index = Math.Max(startIndex, 0); index < buffer.Count; index++)
        {
            if (FurionHostSurfaceBoundary.IsIgnoredRegistration(buffer[index], assembly))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 构建插件模块，返回按顺序排好的模块实例
    /// </summary>
    /// <remarks>
    /// 超时按看门狗超时抛出，其余异常包装成模块异常抛出。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="environment">插件环境</param>
    /// <param name="assembly">插件入口程序集</param>
    /// <param name="buffer">按插件隔离的服务集合缓冲</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模块实例与描述符，按装配顺序排列</returns>
    /// <exception cref="FurionModuleException">模块声明非法，或模块回调出错时抛出</exception>
    /// <exception cref="FurionPluginOperationException">模块超时或启动预算耗尽时抛出</exception>
    private async Task<List<(IFurionModule Module, FurionModuleDescriptor Descriptor)>> AssembleModuleBuildersAsync(
        string pluginId, IFurionPluginEnvironment environment, Assembly assembly, ServiceCollection buffer,
        ILogger logger, CancellationToken cancellationToken)
    {
        var descriptors = FurionModuleDiscovery.DiscoverInPlugin(assembly, pluginId);
        RejectExternalModuleOrdering(pluginId, descriptors);
        var plan = FurionModulePlanner.Create(descriptors, ignoreMissingReferences: true);
        var hostEnvironment = _services.GetRequiredService<IWebHostEnvironment>();
        var rootConfiguration = _services.GetRequiredService<IConfiguration>();
        var pluginOptions = _options.Snapshot();
        var moduleInstances = new List<(IFurionModule, FurionModuleDescriptor)>(descriptors.Count);
        var deadline = _timeProvider.GetUtcNow() + _options.PluginHost.StartupTimeout;
        var moduleTimeout = _options.PluginHost.StartupTimeout;

        TimeSpan RemainingBudget()
        {
            var remaining = deadline - _timeProvider.GetUtcNow();
            return remaining > TimeSpan.Zero
                ? remaining
                : throw FurionPluginOperationException.WatchdogTimeout(pluginId, FurionDefaults.WatchdogActivationPhase,
                    moduleTimeout);
        }

        var currentModuleName = pluginId;
        var currentStage = "construct";
        try
        {
            foreach (var descriptor in plan.Descriptors)
            {
                currentModuleName = descriptor.ModuleType.Name;
                currentStage = "construct";
                IFurionModule? module = null;
                await FurionPluginWatchdog.RunLifecycleAsync(
                    _ =>
                    {
                        module = (IFurionModule)Activator.CreateInstance(descriptor.ModuleType)!;
                        return Task.CompletedTask;
                    },
                    RemainingBudget(), pluginId, FurionDefaults.WatchdogActivationPhase, logger, _timeProvider,
                    cancellationToken).ConfigureAwait(false);
                var created = module!;
                moduleInstances.Add((created, descriptor));
                var builderContext = new FurionModuleBuilderContext(
                    environment,
                    buffer,
                    hostEnvironment,
                    new FurionLoggingBuilder(buffer),
                    rootConfiguration,
                    pluginOptions,
                    _loggerFactory)
                { PluginDocumentation = new FurionPluginDocumentationAdapter(pluginId, this) };
                currentStage = nameof(IFurionModule.ConfigureBuilder);
                await FurionPluginWatchdog.RunLifecycleAsync(
                    _ =>
                    {
                        created.ConfigureBuilder(builderContext);
                        return Task.CompletedTask;
                    },
                    RemainingBudget(), pluginId, FurionDefaults.WatchdogActivationPhase, logger, _timeProvider,
                    cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            var disposeCall = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase,
                _options.PluginHost.ShutdownTimeout, logger, _timeProvider, CancellationToken: CancellationToken.None);
            for (var index = moduleInstances.Count - 1; index >= 0; index--)
            {
                await FurionPluginWatchdog.DisposeResourceAsync(moduleInstances[index].Item1, disposeCall)
                    .ConfigureAwait(false);
            }

            if (FurionPluginAssemblyLoader.IsWatchdogTimeout(exception))
            {
                throw;
            }

            throw FurionModuleException.Failed($"{currentModuleName} ({pluginId})", currentStage, exception);
        }

        return moduleInstances;
    }

    /// <summary>
    /// 拒绝插件模块对宿主或其他插件声明先后顺序
    /// </summary>
    /// <remarks>
    /// 插件模块只能在本次发现的插件模块之间排序。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="descriptors">插件模块描述符</param>
    /// <exception cref="FurionModuleException">引用宿主模块或本次未发现的模块时抛出</exception>
    private void RejectExternalModuleOrdering(string pluginId, IReadOnlyList<FurionModuleDescriptor> descriptors)
    {
        if (descriptors.Count == 0)
        {
            return;
        }

        var ownTypes = descriptors.Select(static descriptor => descriptor.ModuleType).ToHashSet();
        var hostTypes = _services.GetService<FurionModuleComposition>()?.HostModuleTypeNames ??
                        new HashSet<string>();
        foreach (var descriptor in descriptors)
        {
            foreach (var referenced in descriptor.After)
            {
                ThrowIfHostModule(descriptor, referenced, hostTypes, nameof(FurionModuleAttribute.After), pluginId);
                ThrowIfMissingModule(descriptor, referenced, ownTypes, nameof(FurionModuleAttribute.After));
            }

            foreach (var referenced in descriptor.Before)
            {
                ThrowIfHostModule(descriptor, referenced, hostTypes, nameof(FurionModuleAttribute.Before), pluginId);
                ThrowIfMissingModule(descriptor, referenced, ownTypes, nameof(FurionModuleAttribute.Before));
            }
        }
    }

    /// <summary>
    /// 引用的类型不在本次插件模块集合时抛出缺失
    /// </summary>
    /// <param name="descriptor">插件模块描述符</param>
    /// <param name="referenced">被引用的类型</param>
    /// <param name="ownTypes">本次发现的插件模块类型集合</param>
    /// <param name="declarationName">声明所在的参数名</param>
    /// <exception cref="FurionModuleException">被引用类型不在插件模块集合时抛出</exception>
    private static void ThrowIfMissingModule(FurionModuleDescriptor descriptor, Type referenced, HashSet<Type> ownTypes,
        string declarationName)
    {
        if (!ownTypes.Contains(referenced))
        {
            throw FurionModuleException.Missing(descriptor.ModuleTypeName, referenced.FullName ?? referenced.Name,
                declarationName);
        }
    }

    /// <summary>
    /// 引用的类型是宿主模块时抛出冲突
    /// </summary>
    /// <param name="descriptor">插件模块描述符</param>
    /// <param name="referenced">被引用的类型</param>
    /// <param name="hostTypes">宿主模块类型全名集合</param>
    /// <param name="declarationName">声明所在的参数名</param>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="FurionModuleException">被引用类型是宿主模块时抛出</exception>
    private static void ThrowIfHostModule(FurionModuleDescriptor descriptor, Type referenced,
        IReadOnlySet<string> hostTypes, string declarationName, string pluginId)
    {
        if (referenced.FullName is not { } referencedName || !hostTypes.Contains(referencedName))
        {
            return;
        }

        throw FurionModuleException.Conflict(
            descriptor.ModuleTypeName,
            $"plugin '{pluginId}' declares {declarationName} on host module '{referenced.FullName}', but plugin modules are only ordered among themselves");
    }

    /// <summary>
    /// 把插件程序集登记为发现来源
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="assembly">插件程序集</param>
    /// <returns>扫描类型数、装载条数、失败条数与装载耗时</returns>
    private async Task<(int Scanned, int Loaded, int Failed, TimeSpan Elapsed)> RegisterDiscoverySourceAsync(
        FurionPluginRecord record, Assembly assembly)
    {
        return await _discoveryBridge.RegisterAsync(record, assembly).ConfigureAwait(false);
    }

    /// <summary>
    /// 退役插件的发现来源
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">退役缘由</param>
    private void RetireDiscoverySource(string pluginId, FurionDiscoveryRetireReason reason)
    {
        _discoveryBridge.Retire(pluginId, reason);
    }

    /// <summary>
    /// 写入原生应用部件与清单端点的发现观察记录
    /// </summary>
    /// <param name="discovery">发现观测存储</param>
    /// <param name="record">插件记录</param>
    /// <param name="assembly">插件程序集</param>
    /// <exception cref="ArgumentNullException">观测存储、插件记录或程序集为空时抛出</exception>
    private async Task RecordObservationsAsync(IFurionDiscoveryStore discovery, FurionPluginRecord record,
        Assembly assembly)
    {
        await _discoveryBridge.RecordObservationsAsync(discovery, record, assembly).ConfigureAwait(false);
    }

    /// <summary>
    /// 获取插件的受管资源集合
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="resources">插件资源集合，未装载时为空</param>
    /// <returns>插件已装载返回真</returns>
    internal bool TryGetResources(string pluginId, out FurionPluginResourceLedger? resources)
    {
        if (_runtimes.TryGetValue(pluginId, out var runtime))
        {
            resources = runtime.Resources;
            return true;
        }

        resources = null;
        return false;
    }

    /// <summary>
    /// 释放插件入口实例
    /// </summary>
    /// <remarks>
    /// 入口可释放对象限时释放，超时或异常只记日志，不阻断卸载。
    /// </remarks>
    /// <param name="instance">插件入口实例</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async ValueTask DisposePluginInstanceAsync(object instance, string pluginId, ILogger logger,
        CancellationToken cancellationToken)
    {
        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase,
            _options.PluginHost.ShutdownTimeout, logger, _timeProvider, CancellationToken: cancellationToken);
        await FurionPluginWatchdog.DisposeResourceAsync(instance, call);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 停用后不再接受新请求或新事件，在飞请求被取消。
    /// 单步失败只记日志，不阻断后续清理。
    /// 发起停用的请求还在跑时推迟释放，抛错时插件登记为待重启。
    /// </remarks>
    /// <exception cref="ArgumentNullException">插件记录为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">等待生命周期门超过上限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task DeactivateAsync(FurionPluginRecord record,
        FurionDiscoveryRetireReason reason = FurionDiscoveryRetireReason.Disabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var pluginId = record.PluginId;
        using var lifecycleGate = _lifecycleGates.Acquire(pluginId);
        var gateWaitTimeout = LifecycleGateWaitTimeout;
        using var gateWait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        gateWait.CancelAfter(gateWaitTimeout);
        try
        {
            await lifecycleGate.Signal.WaitAsync(gateWait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw FurionPluginOperationException.WatchdogTimeout(pluginId, FurionDefaults.WatchdogShutdownPhase,
                gateWaitTimeout);
        }

        try
        {
            await FurionAmbientPluginContext
                .RunAsync(pluginId, () => DeactivateCoreAsync(record, reason, cancellationToken))
                .ConfigureAwait(false);
        }
        finally
        {
            lifecycleGate.Signal.Release();
        }
    }

    /// <summary>
    /// 摘除插件运行时、登记面与装载上下文
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="reason">发现来源退役缘由</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task DeactivateCoreAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason,
        CancellationToken cancellationToken)
    {
        var pluginId = record.PluginId;
        var logger = _loggerFactory.CreateLogger(FurionLogCategories.ForPlugin(pluginId));
        var tracker = _services.GetService<FurionPluginRequestTracker>();
        IDisposable? initiatorExemption = null;
        var initiatorRequestId = 0L;
        if (tracker is not null)
        {
            initiatorExemption = TryExemptCurrentRequest(tracker, pluginId, out initiatorRequestId);
        }

        using var initiatorExemptionScope = initiatorExemption;
        var initiatorInFlight = initiatorExemption is not null;
        DisconnectLongLivedRequests(pluginId, logger);
        var runtime = _runtimes.TryRemove(pluginId, out var removedRuntime) ? removedRuntime : null;
        if (runtime is null)
        {
            logger.LogDebug(
                record.Manifest.Shape is FurionPluginShape.Frontend
                    ? "Plugin {PluginId} is a frontend-only plugin and has no runtime entry to remove; its static surface is retired below."
                    : "Plugin {PluginId} had no runtime entry to remove; the runtime table is already clean for it, but the remaining registration surfaces are still retired.",
                pluginId);
        }
        else
        {
            logger.LogInformation(
                "Plugin {PluginId} runtime entry removed; {Remaining} entry(ies) remain in the runtime table.",
                pluginId, _runtimes.Count);
        }

        var mount = record.Manifest.MountAt;
        SafelyRetire(() => _services.GetService<FurionPluginAdministrationBoundary>()?.Remove(pluginId), logger,
            pluginId, "remove administration contract declarations");
        var hadPluginEndpoints = (_services.GetService<FurionPluginEndpointDataSource>()?.CountPlugin(pluginId) ?? 0) > 0;
        SafelyRetire(() => _services.GetService<FurionPluginEndpointDataSource>()?.RemovePlugin(pluginId), logger,
            pluginId, "remove endpoints");
        SafelyRetire(
            () => _services.GetRequiredService<FurionPluginPipelineTable>()
                .Remove(pluginId, mount, _options.RoutePrefix), logger, pluginId, "remove middleware");
        SafelyRetire(() => _services.GetService<FurionProviderLoginRegistry>()?.Remove(pluginId), logger, pluginId,
            "remove provider login registration");
        if (runtime is not null)
        {
            var assembly = runtime.Assembly;
            SafelyRetire(() => FurionApplicationParts.Remove(_services, assembly, pluginId, hadPluginEndpoints, evictRouting: !initiatorInFlight), logger, pluginId,
                "remove application parts");
        }

        await SafelyRetireAsync(
            () => _eventBus is FurionEventBus concreteBus ? concreteBus.RemoveAllAsync(pluginId) : Task.CompletedTask,
            logger, pluginId, "remove event subscriptions").ConfigureAwait(false);
        if (_services.GetService<FurionPluginRequestTracker>() is { } requestTracker)
        {
            SafelyRetire(() =>
            {
                using var exemption = TryExemptCurrentRequest(requestTracker, pluginId, out _);
                var canceled = requestTracker.CancelAll(pluginId);
                if (canceled > 0)
                {
                    logger.LogInformation("Canceled {Count} in-flight request(s) of plugin {PluginId}.", canceled,
                        pluginId);
                }
            }, logger, pluginId, "cancel in-flight requests");

            if (reason == FurionDiscoveryRetireReason.Uninstalled)
            {
                SafelyRetire(() => requestTracker.Forget(pluginId), logger, pluginId,
                    "forget request retirement marker");
            }
        }

        var stopTimedOut = false;
        var requestsDrained = true;
        var released = false;
        var cacheEvictionIncomplete = false;
        IServiceProvider? quarantinedProvider = null;
        var cacheEvictionBudget = _options.PluginHost.CacheEvictionBudget
            ?? TimeSpan.FromTicks(Math.Max(_options.PluginHost.ShutdownTimeout.Ticks, s_cacheEvictionMinimumBudget.Ticks));
        try
        {
            if (runtime is not null)
            {
                var context = CreateContext(record, runtime);
                try
                {
                    await FurionPluginWatchdog.RunLifecycleAsync(ct => runtime.Instance.StopAsync(context, ct),
                        _options.PluginHost.ShutdownTimeout, pluginId, FurionDefaults.WatchdogShutdownPhase, logger,
                        _timeProvider, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    stopTimedOut = FurionPluginAssemblyLoader.IsWatchdogTimeout(ex);
                    var errorCode = ex is FurionException failure ? FurionErrorCodes.Resolve(pluginId, failure) : null;
                    logger.LogError(ex, "Plugin {PluginId} failed to stop. ErrorCode={ErrorCode}.", pluginId,
                        errorCode);
                }
            }

            if (_hostedBridges.TryRemove(pluginId, out var bridge))
            {
                try
                {
                    await bridge.StopAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "Stopping hosted services of plugin {PluginId} failed; the remaining cleanup continues.",
                        pluginId);
                }
            }

            if (_services.GetService<FurionPluginRequestTracker>() is { } drainTracker)
            {
                IAsyncDisposable? gatePause = null;
                if (_pauseChangeGate is not null)
                {
                    try
                    {
                        gatePause = await _pauseChangeGate(cancellationToken).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }

                try
                {
                    requestsDrained = await WaitForInFlightRequestsAsync(pluginId, drainTracker, logger)
                        .ConfigureAwait(false);
                }
                finally
                {
                    if (gatePause is not null)
                    {
                        await gatePause.DisposeAsync().ConfigureAwait(false);
                    }
                }
            }

            var canRelease = !stopTimedOut && requestsDrained && !initiatorInFlight;
            SafelyRetire(() => RetireDiscoverySource(pluginId, reason), logger, pluginId, "retire discovery source");
            if (!canRelease)
            {
                SafelyRetire(() => quarantinedProvider = QuarantineDynamicServices(pluginId), logger,
                    pluginId, "quarantine dynamic services");
            }

            if (runtime is not null && canRelease)
            {
                try
                {
                    var eviction = _options.CacheEviction.Enabled
                        ? await FurionCacheAnchorReleaser.EvictAllAsync(_services, runtime.Assembly, pluginId, logger,
                            _timeProvider, cacheEvictionBudget, _options.CacheEviction, CancellationToken.None)
                        : new FurionCacheEvictionResult(0, 0);
                    cacheEvictionIncomplete = eviction.HasIncomplete;
                    if (!_options.CacheEviction.Enabled)
                    {
                        logger.LogWarning(
                            "Cache anchor eviction is disabled by configuration; plugin {PluginId} may stay referenced until the process restarts.",
                            pluginId);
                    }

                    if (eviction.HasFailures)
                    {
                        logger.LogWarning(
                            "Cache eviction failed for {FailedAnchorCount} anchor(s) of plugin {PluginId}; if the load context survives the reclamation window, the plugin is reported as restart-pending.",
                            eviction.FailedAnchors, pluginId);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "Evicting process-level caches of plugin {PluginId} failed; the remaining cleanup continues.",
                        pluginId);
                }

            }

            RefreshApplicationApiSurface(logger, reason);

            if (runtime is not null)
            {
                if (!canRelease)
                {
                    if (initiatorInFlight && requestsDrained)
                    {
                        logger.LogInformation(
                            "Plugin {PluginId} is being deactivated by its own request; the entry, resources and load context are released after that request finishes.",
                            pluginId);
                        ScheduleDeferredSelfRelease(record, runtime, reason, tracker, initiatorRequestId, logger, quarantinedProvider);
                    }
                    else
                    {
                        var pendingReason = reason == FurionDiscoveryRetireReason.Uninstalled
                            ? FurionDefaults.PendingRestartReasonUnload
                            : FurionDefaults.PendingRestartReasonDisable;
                        _services.GetService<FurionPendingLedger>()
                            ?.RegisterRestart(pluginId, record.Manifest.Version, pendingReason);
                        logger.LogWarning(
                            "Plugin {PluginId} stop or in-flight requests did not finish within the bounded wait; its resources, entry and load context are kept until the host restarts and the plugin is marked restart-pending.",
                            pluginId);
                    }
                }
                else
                {
                    await ReleaseRuntimeAsync(runtime, pluginId, logger).ConfigureAwait(false);
                    released = true;
                }
            }
        }
        catch (Exception exception) when (runtime is not null && !released)
        {
            var pendingReason = reason == FurionDiscoveryRetireReason.Uninstalled
                ? FurionDefaults.PendingRestartReasonUnload
                : FurionDefaults.PendingRestartReasonDisable;
            _services.GetService<FurionPendingLedger>()
                ?.RegisterRestart(pluginId, record.Manifest.Version, pendingReason);
            logger.LogWarning(exception,
                "Deactivating plugin {PluginId} did not finish; its resources, entry and load context are kept until the host restarts and the plugin is marked restart-pending.",
                pluginId);
            throw;
        }
        finally
        {
            FurionInvocationStallMonitor.Clear(pluginId);
            FurionAbandonedInvocationCensus.Clear(pluginId);
            _services.GetService<FurionPluginHealthCheckExecutor>()?.RemovePlugin(pluginId);
            SafelyRetire(() => _services.GetService<FurionPluginHealthCheckRegistry>()?.RemovePlugin(pluginId), logger,
                pluginId, "remove health checks");

            if (reason == FurionDiscoveryRetireReason.Uninstalled && (runtime is null || released))
            {
                FurionInvocationTimeoutQuarantine.Remove(pluginId);
            }

            if (runtime is not null && released)
            {
                if (cacheEvictionIncomplete)
                {
                    var incompleteReason = reason == FurionDiscoveryRetireReason.Uninstalled
                        ? FurionDefaults.PendingRestartReasonUnload
                        : FurionDefaults.PendingRestartReasonDisable;
                    _services.GetService<FurionPendingLedger>()
                        ?.RegisterRestart(pluginId, record.Manifest.Version, incompleteReason);
                    logger.LogWarning(
                        "Cache eviction of plugin {PluginId} did not finish within the budget; unload is requested anyway and the plugin stays restart-pending until the context is reclaimed.",
                        pluginId);
                }

                if (ShouldUnloadAfterIncompleteEviction(cacheEvictionIncomplete))
                {
                    runtime.LoadContext.Unload();
                }
            }
        }
    }

    /// <summary>
    /// 自停用延迟释放的兜底延迟
    /// </summary>
    /// <remarks>
    /// 请求注销回调未执行时，30 秒后执行释放。
    /// </remarks>
    private static readonly TimeSpan s_deferredSelfReleaseFallback = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 插件标识到自停用延迟释放完成信号的映射
    /// </summary>
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _deferredSelfReleases = new(StringComparer.Ordinal);

    /// <summary>
    /// 判断插件是否有尚未完成的自停用延迟释放
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>存在未完成的自停用延迟释放返回真</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal bool HasPendingDeferredSelfRelease(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return _deferredSelfReleases.ContainsKey(pluginId);
    }

    /// <summary>
    /// 创建插件上下文
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="runtime">插件运行时快照</param>
    /// <param name="environment">插件环境，默认空时按插件记录重新构造</param>
    /// <returns>插件上下文</returns>
    private FurionPluginContext CreateContext(FurionPluginRecord record, FurionPluginRuntime runtime,
        IFurionPluginEnvironment? environment = null)
    {
        var registry = _services.GetRequiredService<FurionDynamicServiceRegistry>();
        var hostLifetimes = _services.GetService<FurionHostServiceLifetimes>();
        var administrationBoundary = _services.GetService<FurionPluginAdministrationBoundary>();
        var combinedServices = new FurionPluginServiceScope(
            record.PluginId,
            () => registry.GetPluginProvider(record.PluginId),
            _services,
            _identityProvider,
            _crossPluginResolver.Resolve,
            record.Manifest.MountAt is not FurionPluginMountSlot.Plugin,
            grantPluginAdministration: record.Manifest.MountAt is FurionPluginMountSlot.Admin,
            blockHostScopedFallback: true,
            isHostScoped: hostLifetimes is null ? null : hostLifetimes.IsScoped,
            crossPluginCanResolve: _crossPluginResolver.CanResolve,
            isProtectedAdministrationContract: administrationBoundary is null ? null : type => administrationBoundary.IsProtectedFor(record.PluginId, type));
        environment ??= new FurionPluginEnvironment(
            record.PluginId,
            record.InstallPath,
            Path.Combine(_services.GetRequiredService<IHostEnvironment>().ContentRootPath,
                _options.PluginHost.DataDirectory, record.PluginId),
            _services.GetRequiredService<IConfiguration>()
                .GetSection(FurionDefaults.PluginsConfigurationSectionPrefix + record.PluginId));
        return new FurionPluginContext(
            record.Manifest,
            combinedServices,
            _loggerFactory.CreateLogger(FurionLogCategories.ForPlugin(record.PluginId)),
            runtime.EventBus,
            environment,
            runtime.Resources);
    }

    /// <summary>
    /// 单插件运行时快照
    /// </summary>
    /// <remarks>
    /// 装载上下文回收后插件类型才能释放。
    /// 入口实例、模块实例、资源集合与事件总线视图由运行时宿主释放，持有者不要自行释放。
    /// </remarks>
    /// <param name="loadContext">装载上下文</param>
    /// <param name="assembly">插件程序集</param>
    /// <param name="instance">插件实例</param>
    /// <param name="pluginType">插件入口类型</param>
    /// <param name="resources">受管可释放资源集合</param>
    /// <param name="manifest">插件清单</param>
    /// <param name="eventBus">绑定本插件归属的事件总线视图</param>
    private sealed class FurionPluginRuntime(
        AssemblyLoadContext loadContext,
        Assembly assembly,
        IFurionPlugin instance,
        Type pluginType,
        FurionPluginResourceLedger resources,
        FurionPluginManifest manifest,
        FurionOwnedEventBus eventBus)
    {
        /// <summary>
        /// 插件装载上下文
        /// </summary>
        public AssemblyLoadContext LoadContext { get; } = loadContext;

        /// <summary>
        /// 插件入口程序集
        /// </summary>
        public Assembly Assembly { get; } = assembly;

        /// <summary>
        /// 插件入口实例
        /// </summary>
        public IFurionPlugin Instance { get; } = instance;

        /// <summary>
        /// 插件入口类型
        /// </summary>
        public Type PluginType { get; } = pluginType;

        /// <summary>
        /// 插件受管资源
        /// </summary>
        public FurionPluginResourceLedger Resources { get; } = resources;

        /// <summary>
        /// 插件清单
        /// </summary>
        public FurionPluginManifest Manifest { get; } = manifest;

        /// <summary>
        /// 绑定本插件归属的事件总线视图
        /// </summary>
        public FurionOwnedEventBus EventBus { get; } = eventBus;

        /// <summary>
        /// 插件模块实例，按装配顺序排列
        /// </summary>
        /// <remarks>
        /// 未绑定时为空数组。
        /// </remarks>
        public IReadOnlyList<IFurionModule> Modules => _modules ?? [];

        /// <summary>
        /// 插件模块实例存储
        /// </summary>
        private IFurionModule[]? _modules;

        /// <summary>
        /// 绑定插件模块实例
        /// </summary>
        /// <param name="modules">模块实例，按装配顺序排列</param>
        /// <exception cref="ArgumentNullException">模块清单为空时抛出</exception>
        /// <exception cref="InvalidOperationException">重复绑定时抛出</exception>
        public void AttachModules(IReadOnlyList<IFurionModule> modules)
        {
            ArgumentNullException.ThrowIfNull(modules);
            if (_modules is not null)
            {
                throw new InvalidOperationException("Plugin modules were already attached to this runtime.");
            }

            _modules = [.. modules];
        }
    }
}
