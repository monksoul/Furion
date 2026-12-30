// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Hosting.Caching;
using Furion.Hosting.Mvc.Views;
using Furion.Modules.Activation;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Frontend;
using Furion.Web.Pipeline;
using Furion.Web.SignalR;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.Options;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时宿主的激活与失败回滚分部
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 装载并启动插件
    /// </summary>
    /// <remarks>
    /// 失败时撤销已做的登记。
    /// 装载上下文弱引用与推迟卸载标记随异常带出。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginOperationException">插件记录缺少入口程序集时抛出</exception>
    /// <exception cref="FurionPluginActivationAttemptException">激活失败时抛出，原始异常在内层</exception>
    private async Task ActivateInnerAsync(FurionPluginRecord record, string pluginId, CancellationToken cancellationToken)
    {
        var mount = record.Manifest.MountAt;
        var runtimeLogger = _loggerFactory.CreateLogger(FurionLogCategories.ForPlugin(pluginId));
        var entryFile = record.Entry;
        if (string.IsNullOrWhiteSpace(entryFile))
        {
            throw FurionPluginOperationException.ActivationFailed(pluginId, FurionDefaults.WatchdogActivationPhase, "entry assembly", new InvalidOperationException($"Plugin '{pluginId}' has no entry assembly recorded. In-process plugins must declare 'entry' in the manifest."));
        }
        var (loadContext, assembly, pluginType, instance) = FurionPluginAssemblyLoader.Load(pluginId, record.InstallPath, entryFile, _options.PluginHost.StartupTimeout, runtimeLogger, _timeProvider, mount, _options.RoutePrefix, record.Manifest.HostAssemblies);
        var pluginConfiguration = _services.GetRequiredService<IConfiguration>().GetSection(FurionDefaults.PluginsConfigurationSectionPrefix + pluginId);
        var dataPath = Path.Combine(_services.GetRequiredService<IHostEnvironment>().ContentRootPath, _options.PluginHost.DataDirectory, pluginId);
        var environment = new FurionPluginEnvironment(pluginId, record.InstallPath, dataPath, pluginConfiguration);
        var eventBus = new FurionOwnedEventBus(
            _eventBus,
            pluginId,
            _services.GetService<IFurionTenant>(),
            _loggerFactory.CreateLogger(FurionLogCategories.Security));
        var moduleLoggerFactory = new FurionPluginLoggerFactory(pluginId, _loggerFactory);
        var runtime = new FurionPluginRuntime(loadContext, assembly, instance, pluginType, new FurionPluginResourceLedger(_loggerFactory.CreateLogger(FurionLogCategories.ForPlugin(pluginId)), _options.PluginHost.ShutdownTimeout, pluginId, _timeProvider), record.Manifest, eventBus, moduleLoggerFactory);
        _runtimes[pluginId] = runtime;
        WireUnloadDiagnostic(loadContext, pluginId);
        var startAttempted = false;

        try
        {
            var dynamicServices = _services.GetRequiredService<FurionDynamicServiceRegistry>();
            dynamicServices.Register(pluginId, ServiceDescriptor.Singleton<IFurionPluginIdentityProvider>(new FurionPluginIdentitySelfProvider(pluginId, _identityProvider, _loggerFactory.CreateLogger(FurionLogCategories.Security))));

            FurionApplicationParts.Add(_services, assembly);

            var buffer = new ServiceCollection();
            buffer.AddSingleton<IFurionPluginEnvironment>(environment);
            FurionHubAuthorizationSetup.Register(buffer, pluginId, _services);

            buffer.AddLogging(logging => logging.AddProvider(new FurionPluginHostLoggerProvider(pluginId, _loggerFactory)));
            if (_services.GetService<IApiDescriptionGroupCollectionProvider>() is { } applicationApiSurface)
            {
                var prefixBody = mount.GetPrefixBody(pluginId, _options.RoutePrefix);
                var apiSurface = new FurionPluginApiSurface(string.IsNullOrEmpty(prefixBody) ? string.Empty : "/" + prefixBody, assembly, applicationApiSurface);
                buffer.TryAdd(ServiceDescriptor.Singleton<IFurionApiSurface>(apiSurface));
                buffer.TryAdd(ServiceDescriptor.Singleton(apiSurface.Own));
            }

            var pluginRegistrationStart = buffer.Count;
            var moduleInstances = await AssembleModuleBuildersAsync(pluginId, environment, assembly, buffer, moduleLoggerFactory, runtimeLogger, cancellationToken).ConfigureAwait(false);
            runtime.AttachModules([.. moduleInstances.Select(static entry => entry.Module)]);
            FurionApplicationParts.Add(_services, assembly);

            foreach (var descriptor in buffer)
            {
                if (descriptor.ServiceType == typeof(FurionPerConsumerRegistration)
                    && descriptor.ImplementationInstance is FurionPerConsumerRegistration perConsumer)
                {
                    dynamicServices.Register(pluginId, perConsumer);
                    continue;
                }

                dynamicServices.Register(pluginId, descriptor);
            }

            RegisterAdministrationContracts(pluginId, record.Manifest.AdministrationContracts, buffer);

            EnsureSingleProviderContracts(dynamicServices, pluginId);

            await ReportIgnoredHostSurfaceRegistrationsAsync(pluginId, assembly, buffer, pluginRegistrationStart, runtimeLogger, cancellationToken).ConfigureAwait(false);

            var grantsHostPlatformServices = record.Manifest.MountAt is not FurionPluginMountSlot.Plugin;
            dynamicServices.SetHostPlatformAccess(pluginId, grantsHostPlatformServices);
            var grantsPluginAdministration = record.Manifest.MountAt is FurionPluginMountSlot.Admin;
            dynamicServices.SetPluginAdministrationAccess(pluginId, grantsPluginAdministration);
            var administrationBoundary = _services.GetService<FurionPluginAdministrationBoundary>();
            var hostLifetimes = _services.GetService<FurionHostServiceLifetimes>();
            var pluginServices = new FurionPluginServiceScope(
                pluginId,
                () => dynamicServices.GetPluginProvider(pluginId),
                _services,
                _identityProvider,
                _crossPluginResolver.Resolve,
                grantsHostPlatformServices,
                grantPluginAdministration: grantsPluginAdministration,
                blockHostScopedFallback: true,
                isHostScoped: hostLifetimes is null ? null : hostLifetimes.IsScoped,
                crossPluginCanResolve: _crossPluginResolver.CanResolve,
                isProtectedAdministrationContract: administrationBoundary is null ? null : type => administrationBoundary.IsProtectedFor(pluginId, type));

            await ValidatePluginOptionsAsync(pluginId, buffer, pluginServices, runtimeLogger, cancellationToken).ConfigureAwait(false);
            var endpointSource = _services.GetRequiredService<FurionPluginEndpointDataSource>();
            var pipelineTable = _services.GetRequiredService<FurionPluginPipelineTable>();
            var serverFeatures = (_services.GetService<IServer>()?.Features) ?? new FeatureCollection();
            var activationPipeline = new FurionPluginActivationPipeline(pluginId, mount, pluginServices, endpointSource, pipelineTable, serverFeatures, _options.RoutePrefix);

            foreach (var declaration in record.Manifest.Endpoints)
            {
                endpointSource.Add(FurionDeclarativeEndpointFactory.Create(pluginId, declaration, assembly, pluginServices, record.InstallPath, mount, _options.RoutePrefix));
            }

            var moduleAppStart = _timeProvider.GetTimestamp();
            await FurionPluginModuleApplicator.ApplyAppPhaseAsync(
                [.. moduleInstances.Select(static entry => (ModuleName: entry.Descriptor.ModuleType.Name, ConfigureApp: (Action<FurionModuleAppContext>)entry.Module.ConfigureApp))],
                () => new FurionModuleAppContext(environment, activationPipeline, _options.Snapshot(), moduleLoggerFactory, _services),
                _options.PluginHost.StartupTimeout,
                moduleAppStart,
                pluginId,
                runtimeLogger,
                _timeProvider,
                cancellationToken).ConfigureAwait(false);

            if (FurionPluginHomeValidator.Validate(record, _options.RoutePrefix, _services, endpointSource) is { } homeReason)
            {
                throw string.IsNullOrWhiteSpace(record.Manifest.Home)
                    ? FurionPluginOperationException.RootConflict(pluginId, homeReason)
                    : FurionPluginOperationException.HomeUnresolved(pluginId, record.Manifest.Home!, homeReason);
            }

            activationPipeline.Attach();
            dynamicServices.Seal(pluginId);

            var ownContainer = dynamicServices.GetPluginProvider(pluginId);
            foreach (var loggerProvider in ownContainer.GetServices<ILoggerProvider>())
            {
                if (loggerProvider is IDisposable
                    && AssemblyLoadContext.GetLoadContext(loggerProvider.GetType().Assembly) == loadContext)
                {
                    runtime.Resources.Register(loggerProvider);
                }
            }

            if (_services.GetService<FurionProviderLoginRegistry>() is { } providerLogins)
            {
                FurionAuthenticationEntry.RegisterProviderLogin(providerLogins, pluginId, record.Manifest.Name, ownContainer, runtimeLogger);
            }
            var hostedBridge = FurionPluginHostedServiceBridge.Create(ownContainer, pluginId, _loggerFactory, _timeProvider, _options);

            var context = CreateContext(record, runtime, environment);
            var activationTimestamp = Stopwatch.GetTimestamp();
            startAttempted = true;
            await FurionPluginWatchdog.RunLifecycleAsync(ct => runtime.StartAsync(context, ct), _options.PluginHost.StartupTimeout, pluginId, FurionDefaults.WatchdogStartupPhase, runtimeLogger, _timeProvider, cancellationToken).ConfigureAwait(false);

            _hostedBridges[pluginId] = hostedBridge;
            await hostedBridge.StartAsync(cancellationToken).ConfigureAwait(false);
            _services.GetService<FurionPluginRequestTracker>()?.Resume(pluginId);

            var activationDeadline = _timeProvider.GetUtcNow() + _options.PluginHost.StartupTimeout;
            var activationTimeout = _options.PluginHost.StartupTimeout;

            TimeSpan RemainingBudget()
            {
                var remaining = activationDeadline - _timeProvider.GetUtcNow();
                return remaining > TimeSpan.Zero
                    ? remaining
                    : throw FurionPluginOperationException.WatchdogTimeout(pluginId,
                        FurionDefaults.WatchdogActivationPhase, activationTimeout);
            }

            await FurionPluginWatchdog.RunLifecycleAsync(
                _ =>
                {
                    CollectStartupNotices(pluginId, ownContainer, runtimeLogger);
                    CollectFrontendScripts(pluginId, ownContainer, runtimeLogger);
                    return Task.CompletedTask;
                },
                RemainingBudget(), pluginId, FurionDefaults.WatchdogActivationPhase, runtimeLogger, _timeProvider,
                cancellationToken).ConfigureAwait(false);

            var discoveryResult = (Scanned: 0, Loaded: 0, Failed: 0, Elapsed: TimeSpan.Zero);
            await FurionPluginWatchdog.RunLifecycleAsync(
                async _ =>
                {
                    discoveryResult = await RegisterDiscoverySourceAsync(record, assembly).ConfigureAwait(false);
                },
                RemainingBudget(), pluginId, FurionDefaults.WatchdogActivationPhase, runtimeLogger, _timeProvider,
                cancellationToken).ConfigureAwait(false);
            var (scanned, wired, failed, elapsed) = discoveryResult;
            if (_services.GetService<IFurionDiscoveryStore>() is { } discovery)
            {
                await RecordObservationsAsync(discovery, record, assembly).ConfigureAwait(false);
                await _eventBus.PublishAsync(new FurionDiscoveryCompletedEvent(pluginId, scanned, wired, failed, elapsed), cancellationToken);
            }

            if (_services.GetService<FurionPluginHealthCheckRegistry>() is { } healthChecks)
            {
                healthChecks.RegisterPlugin(pluginId, assembly, context.Services, runtime.Resources);
            }

            var activationElapsedMilliseconds = (long)Math.Max(1.0, (Stopwatch.GetTimestamp() - activationTimestamp) * 1000.0 / Stopwatch.Frequency);
            runtimeLogger.LogInformation("Plugin {PluginId} {Version} activated in {ElapsedMilliseconds}ms with {ModuleCount} module(s).", pluginId, record.Manifest.Version, activationElapsedMilliseconds, moduleInstances.Count);
        }
        catch (Exception ex)
        {
            var rollbackLogger = _loggerFactory.CreateLogger(FurionLogCategories.ForPlugin(pluginId));
            var loadContextReference = new WeakReference<AssemblyLoadContext>(loadContext);
            var unloadDeferred = FurionPluginAssemblyLoader.IsWatchdogTimeout(ex);

            try
            {
                SafelyRetire(() => _services.GetService<FurionFrontendScriptCatalog>()?.Remove(pluginId), rollbackLogger, pluginId, "remove frontend script contributions");
                SafelyRetire(() => _services.GetService<FurionPluginAdministrationBoundary>()?.Remove(pluginId), rollbackLogger, pluginId, "remove administration contract declarations");
                if (_hostedBridges.TryRemove(pluginId, out var startedBridge))
                {
                    try
                    {
                        await startedBridge.StopAsync().ConfigureAwait(false);
                    }
                    catch (Exception stopException)
                    {
                        rollbackLogger.LogWarning(stopException, "Stopping hosted services of plugin {PluginId} during activation rollback failed; the original activation error is preserved.", pluginId);
                    }
                }

                SafelyRetire(() => _services.GetRequiredService<FurionPluginPipelineTable>().Remove(pluginId, mount, _options.RoutePrefix), rollbackLogger, pluginId, "remove middleware");
                SafelyRetire(() => RetireDiscoverySource(pluginId, FurionDiscoveryRetireReason.Uninstalled), rollbackLogger, pluginId, "retire discovery source");
                try
                {
                    if (_services.GetService<IFurionDiscoveryStore>() is { } discoveryStore)
                    {
                        await discoveryStore.RemoveAsync(pluginId, CancellationToken.None).ConfigureAwait(false);
                    }
                }
                catch (Exception exception)
                {
                    rollbackLogger.LogWarning(exception, "Removing discovery records of plugin {PluginId} failed; the remaining rollback continues.", pluginId);
                }
                await SafelyRetireAsync(() => _eventBus is FurionEventBus concreteRollbackBus ? concreteRollbackBus.RemoveAllAsync(pluginId) : Task.CompletedTask, rollbackLogger, pluginId, "remove event subscriptions").ConfigureAwait(false);
                if (!unloadDeferred)
                {
                    SafelyRetire(() => runtime.EventBus.Dispose(), rollbackLogger, pluginId, "dispose plugin event subscriptions");
                }

                SafelyRetire(() => FurionApplicationParts.Remove(_services, assembly, pluginId), rollbackLogger, pluginId, "remove application parts");
                SafelyRetire(() => _services.GetService<FurionPluginEndpointDataSource>()?.RemovePlugin(pluginId), rollbackLogger, pluginId, "remove endpoints");
                SafelyRetire(() => _services.GetService<FurionProviderLoginRegistry>()?.Remove(pluginId), rollbackLogger, pluginId, "remove provider login registration");
                if (unloadDeferred)
                {
                    SafelyRetire(() => _services.GetService<FurionDynamicServiceRegistry>()?.Quarantine(pluginId), rollbackLogger, pluginId, "quarantine dynamic services");
                }
                else
                {
                    SafelyRetire(() => _services.GetService<FurionDynamicServiceRegistry>()?.RemovePlugin(pluginId), rollbackLogger, pluginId, "remove dynamic services");
                }

                SafelyRetire(() => _services.GetService<FurionPluginRequestTracker>()?.CancelAll(pluginId), rollbackLogger, pluginId, "cancel in-flight requests");
                if (!unloadDeferred)
                {
                    var eviction = _options.CacheEviction.Enabled
                        ? await FurionCacheAnchorReleaser.EvictAllAsync(_services, assembly, pluginId, rollbackLogger, _timeProvider, TimeSpan.FromTicks(Math.Max(_options.PluginHost.ShutdownTimeout.Ticks, s_cacheEvictionMinimumBudget.Ticks)), _options.CacheEviction, CancellationToken.None)
                        : new FurionCacheEvictionResult(0, 0);
                    if (!_options.CacheEviction.Enabled)
                    {
                        rollbackLogger.LogWarning("Cache anchor eviction is disabled by configuration; plugin {PluginId} may stay referenced until the process restarts.", pluginId);
                    }
                    if (eviction.HasFailures)
                    {
                        rollbackLogger.LogWarning("Cache eviction failed for {FailedAnchorCount} anchor(s) of plugin {PluginId}; if the load context survives the reclamation window, the plugin is reported as restart-pending.", eviction.FailedAnchors, pluginId);
                    }
                    if (eviction.HasIncomplete)
                    {
                        unloadDeferred = true;
                        rollbackLogger.LogWarning("Cache eviction of plugin {PluginId} still has a background anchor running after the budget; its load context will not be unloaded concurrently and the plugin is reported as restart-pending.", pluginId);
                    }

                    SafelyRetire(() => _services.GetService<FurionPluginHealthCheckRegistry>()?.RemovePlugin(pluginId), rollbackLogger, pluginId, "remove health checks");
                }

                SafelyRetire(() => _runtimes.TryRemove(pluginId, out _), rollbackLogger, pluginId, "remove runtime");
                if (!unloadDeferred)
                {
                    if (startAttempted)
                    {
                        await StopFailedStartAsync(runtime, record, pluginId, rollbackLogger);
                    }

                    await ReleaseFailedAsync(runtime, pluginId, rollbackLogger);
                    await SafelyRetireAsync(() => _eventBus is FurionEventBus concreteRollbackBus ? concreteRollbackBus.RemoveAllAsync(pluginId) : Task.CompletedTask, rollbackLogger, pluginId, "remove event subscriptions after release").ConfigureAwait(false);
                }
            }
            finally
            {
                if (!unloadDeferred)
                {
                    var evictionContext = new FurionCacheEvictionContext(pluginId, runtime.Assembly, loadContext, _services);
                    SafelyRetire(() => FurionMvcCacheAnchor.EvictPropertyHelperCache(evictionContext, rollbackLogger), rollbackLogger, pluginId, "evict MVC property helper cache");
                    loadContext.Unload();
                }
            }

            throw new FurionPluginActivationAttemptException(loadContextReference, ex, unloadDeferred);
        }
    }

    /// <summary>
    /// 在看门狗限时内校验插件选项
    /// </summary>
    /// <remarks>
    /// 插件抛出的异常按激活失败归因，超时按看门狗超时处理。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="buffer">插件登记的服务集合</param>
    /// <param name="pluginServices">插件自己的服务视图</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginOperationException">选项取值超时或抛异常时抛出</exception>
    private async Task ValidatePluginOptionsAsync(string pluginId, ServiceCollection buffer, IServiceProvider pluginServices, ILogger logger, CancellationToken cancellationToken)
    {
        await FurionPluginWatchdog.RunLifecycleAsync(
            _ =>
            {
                try
                {
                    ValidatePluginOptions(pluginId, buffer, pluginServices, logger);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    throw FurionPluginOperationException.ActivationFailed(pluginId, FurionDefaults.WatchdogActivationPhase, "options", exception);
                }

                return Task.CompletedTask;
            },
            _options.PluginHost.StartupTimeout,
            pluginId,
            FurionDefaults.WatchdogActivationPhase,
            logger,
            _timeProvider,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 激活期校验插件选项
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="buffer">插件登记的服务集合</param>
    /// <param name="pluginServices">插件自己的服务视图</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="InvalidOperationException">插件选项不满足校验规则时抛出</exception>
    private static void ValidatePluginOptions(string pluginId, ServiceCollection buffer, IServiceProvider pluginServices, ILogger logger)
    {
        var optionTypes = buffer
            .Select(static descriptor => descriptor.ServiceType)
            .Where(static serviceType => !serviceType.ContainsGenericParameters)
            .Where(static serviceType => serviceType.IsGenericType && serviceType.GetGenericArguments().Length == 1)
            .Where(static serviceType => serviceType.GetGenericTypeDefinition() == typeof(IOptions<>) || serviceType.GetGenericTypeDefinition() == typeof(IOptionsMonitor<>))
            .Select(static serviceType => serviceType.GetGenericArguments()[0])
            .Distinct()
            .ToArray();

        foreach (var optionType in optionTypes)
        {
            var accessor = pluginServices.GetService(typeof(IOptions<>).MakeGenericType(optionType));
            var valueProperty = accessor?.GetType().GetProperty("Value");
            if (accessor is null || valueProperty is null)
            {
                continue;
            }

            try
            {
                _ = valueProperty.GetValue(accessor);
            }
            catch (OptionsValidationException exception)
            {
                throw new InvalidOperationException(
                    $"Plugin {pluginId} has invalid options for {optionType.Name}: {string.Join("; ", exception.Failures)}",
                    exception);
            }
        }

        logger.LogDebug("Plugin {PluginId} options validated: {OptionCount} option type(s).", pluginId, optionTypes.Length);
    }

    /// <summary>
    /// 访问管理面契约的提供方类型
    /// </summary>
    /// <remarks>
    /// 一个宿主只允许一个插件提供访问管理面。
    /// 认证守门、令牌签发与吊销由各身份域插件各自提供，可多域并存。
    /// </remarks>
    private static readonly Type[] s_singleOwnerAccessContracts = [typeof(IFurionAccessAdministration)];

    /// <summary>
    /// 确认单一提供方的契约没有被别的插件占用
    /// </summary>
    /// <remarks>
    /// 第二个提供同一契约的插件在激活期失败，安装动作不替换已生效的提供方。
    /// 未提供这类契约的插件不受影响。
    /// </remarks>
    /// <param name="dynamicServices">动态服务注册表</param>
    /// <param name="pluginId">正在激活的插件标识</param>
    /// <exception cref="FurionPluginOperationException">同一契约已由别的插件提供时抛出</exception>
    private static void EnsureSingleProviderContracts(FurionDynamicServiceRegistry dynamicServices, string pluginId)
    {
        foreach (var contract in s_singleOwnerAccessContracts)
        {
            EnsureSingleOwner(dynamicServices, pluginId, contract, "the access administration");
        }
    }

    /// <summary>
    /// 确认契约只有正在激活的插件提供
    /// </summary>
    /// <param name="dynamicServices">动态服务注册表</param>
    /// <param name="pluginId">正在激活的插件标识</param>
    /// <param name="contract">契约类型</param>
    /// <param name="capability">契约覆盖的能力，英文，写进失败消息</param>
    /// <exception cref="FurionPluginOperationException">同一契约已由别的插件提供时抛出</exception>
    private static void EnsureSingleOwner(FurionDynamicServiceRegistry dynamicServices, string pluginId, Type contract, string capability)
    {
        var owners = dynamicServices.GetOwners(contract);
        if (owners is null || !owners.Contains(pluginId, StringComparer.Ordinal))
        {
            return;
        }

        var otherOwner = owners.FirstOrDefault(owner => !string.Equals(owner, pluginId, StringComparison.Ordinal));
        if (otherOwner is null)
        {
            return;
        }

        throw FurionPluginOperationException.ActivationFailed(
            pluginId,
            FurionDefaults.WatchdogActivationPhase,
            FurionTypeNames.Format(contract),
            new InvalidOperationException($"Plugin '{pluginId}' provides '{FurionTypeNames.Format(contract)}', which plugin '{otherOwner}' already provides. A host allows exactly one plugin to provide {capability}; disable or uninstall '{otherOwner}' first."));
    }

    /// <summary>
    /// 拉取插件提供的启动通知
    /// </summary>
    /// <remarks>
    /// 通知只影响横幅展示，拉取失败记警告，不影响插件激活结果。
    /// 拉取超过看门狗限时按激活失败处理。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="pluginServices">插件自己的服务视图</param>
    /// <param name="runtimeLogger">插件日志</param>
    private void CollectStartupNotices(string pluginId, IServiceProvider pluginServices, ILogger runtimeLogger)
    {
        try
        {
            if (pluginServices.GetService<IFurionStartupNoticeProvider>() is not { } provider)
            {
                return;
            }

            _services.GetRequiredService<FurionStartupNoticeCollector>().Collect(pluginId, provider.GetStartupNotices());
        }
        catch (Exception error)
        {
            runtimeLogger.LogWarning(error, "Collecting startup notices from plugin {PluginId} failed; the startup banner omits them.", pluginId);
        }
    }

    /// <summary>
    /// 拉取插件提供的前端脚本
    /// </summary>
    /// <remarks>
    /// 单个提供者或整体拉取失败只记警告，不影响插件激活结果。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="pluginServices">插件自己的服务视图</param>
    /// <param name="runtimeLogger">插件日志</param>
    private void CollectFrontendScripts(string pluginId, IServiceProvider pluginServices, ILogger runtimeLogger)
    {
        try
        {
            var catalog = _services.GetService<FurionFrontendScriptCatalog>();
            if (catalog is null)
            {
                return;
            }

            var scripts = new List<FurionFrontendScript>();
            foreach (var provider in pluginServices.GetServices<IFurionFrontendScriptProvider>())
            {
                try
                {
                    if (provider.GetScripts() is { } provided)
                    {
                        scripts.AddRange(provided);
                    }
                }
                catch (Exception error)
                {
                    runtimeLogger.LogWarning(
                        error,
                        "Collecting frontend scripts from provider {ProviderType} of plugin {PluginId} failed; its scripts are skipped.",
                        provider.GetType().FullName ?? provider.GetType().Name,
                        pluginId);
                }
            }

            catalog.Collect(pluginId, scripts);
        }
        catch (Exception error)
        {
            runtimeLogger.LogWarning(error, "Collecting frontend scripts from plugin {PluginId} failed; its scripts are skipped.", pluginId);
        }
    }

    /// <summary>
    /// 登记插件声明的管理面契约
    /// </summary>
    /// <remarks>
    /// 只登记插件实际注册了对应服务类型的契约，未提供的声明由归属表告警并跳过。
    /// 在插件注册面装配完成后调用。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contracts">清单声明的管理面契约类型全名</param>
    /// <param name="registrations">插件注册面</param>
    private void RegisterAdministrationContracts(string pluginId, IReadOnlyList<string> contracts, IEnumerable<ServiceDescriptor> registrations)
    {
        if (contracts.Count == 0 || _services.GetService<FurionPluginAdministrationBoundary>() is not { } boundary)
        {
            return;
        }

        var providedServiceTypeNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var descriptor in registrations)
        {
            if (descriptor.ServiceType == typeof(FurionPerConsumerRegistration)
                && descriptor.ImplementationInstance is FurionPerConsumerRegistration perConsumer)
            {
                if (perConsumer.ServiceType.FullName is { } perConsumerName)
                {
                    providedServiceTypeNames.Add(perConsumerName);
                }

                continue;
            }

            if (descriptor.ServiceType.FullName is { } name)
            {
                providedServiceTypeNames.Add(name);
            }
        }

        boundary.Register(pluginId, contracts, providedServiceTypeNames);
    }
}
