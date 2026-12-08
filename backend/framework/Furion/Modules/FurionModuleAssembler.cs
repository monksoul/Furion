// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Microsoft.Extensions.Options;

namespace Furion.Modules;

/// <summary>
/// 按计划装配模块的模块引擎
/// </summary>
/// <remarks>
/// 服务期登记模块服务，应用期装配中间件和端点。
/// 两步都按装配计划的顺序执行，应用期结束后释放模块实例。
/// </remarks>
internal static class FurionModuleAssembler
{
    /// <summary>
    /// 运行模块服务期
    /// </summary>
    /// <remarks>
    /// 模块登记失败或超时丢弃未并入的增量，已写入宿主集合的删除与替换不回滚。
    /// 服务期所有模块共用一份启动超时。
    /// </remarks>
    /// <param name="services">宿主服务集合</param>
    /// <param name="options">大脑配置</param>
    /// <param name="seed">引擎种子，无宿主构建器时为空</param>
    /// <param name="descriptors">显式模块描述符，非空时追加，默认空</param>
    /// <returns>模块装配对象</returns>
    /// <exception cref="ArgumentNullException">服务集合或大脑配置为空时抛出</exception>
    /// <exception cref="InvalidOperationException">发现到模块却没有宿主构建器时抛出</exception>
    /// <exception cref="FurionModuleException">模块图非法或模块构建期装配失败时抛出</exception>
    public static FurionModuleComposition RunServicePhase(IServiceCollection services, FurionOptions options, FurionModuleSeed? seed, IReadOnlyList<FurionModuleDescriptor>? descriptors = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        var loggerFactory = seed is null ? FurionModuleSeed.NullLoggers : seed.Loggers;
        var logger = loggerFactory.CreateLogger(FurionLogCategories.Modules);
        var modules = FurionModuleDiscovery.Discover(typeof(FurionModuleAssembler).Assembly, Assembly.GetEntryAssembly(), options.Modules.Assemblies, logger).ToList();
        if (descriptors is not null && descriptors.Count > 0)
        {
            modules = [.. modules, .. descriptors];
        }
        if (seed is null && modules.Count > 0)
        {
            throw new InvalidOperationException($"Module '{modules[0].ModuleTypeName}' cannot be assembled through this entry because no WebApplicationBuilder is available. Call FurionApp.Run so the module graph owns the host builder.");
        }

        var plan = FurionModulePlanner.Create(modules);
        var constructorCache = new FurionModuleConstructorCache();
        var ranges = new List<FurionModuleRegistrationRange>();
        var buildTimeProvider = ResolveServicePhaseTimeProvider(services);
        var moduleTimeout = options.PluginHost.StartupTimeout;
        var moduleStart = buildTimeProvider.GetTimestamp();

        TimeSpan RemainingBudget(string moduleName, string stage)
        {
            var remaining = moduleTimeout - buildTimeProvider.GetElapsedTime(moduleStart);
            return remaining > TimeSpan.Zero
                ? remaining
                : throw FurionModuleException.TimedOut(moduleName, stage, moduleTimeout);
        }

        IFurionModule? pendingModule = null;
        try
        {
            foreach (var descriptor in plan.Descriptors)
            {
                moduleStart = buildTimeProvider.GetTimestamp();
                var delta = new FurionModuleDeltaServiceCollection(services);
                IFurionModule? instance = null;
                GuardModule(descriptor.PluginId, descriptor.ModuleTypeName, "construction", RemainingBudget(descriptor.ModuleTypeName, "construction"), logger, buildTimeProvider, () => instance = constructorCache.Create(descriptor.ModuleType));
                pendingModule = instance;
                var builder = seed!.Builder;
                var context = new FurionModuleBuilderContext(
                    null,
                    delta,
                    builder.Environment,
                    new FurionLoggingBuilder(delta),
                    builder.Configuration,
                    options,
                    loggerFactory);
                try
                {
                    GuardModule(descriptor.PluginId, descriptor.ModuleTypeName, nameof(IFurionModule.ConfigureBuilder), RemainingBudget(descriptor.ModuleTypeName, nameof(IFurionModule.ConfigureBuilder)), logger, buildTimeProvider, () => instance!.ConfigureBuilder(context));
                    delta.Commit();
                }
                catch
                {
                    delta.Detach();
                    throw;
                }

                plan.AddExecutor(new FurionModuleExecution(instance!, descriptor));
                pendingModule = null;
                if (delta.Committed.Count > 0)
                {
                    ranges.Add(new FurionModuleRegistrationRange(delta.Committed, descriptor.Source));
                }
            }
        }
        catch
        {
            ReleaseServicePhaseModules(pendingModule, plan);
            throw;
        }

        ObserveHostServiceLifetimes(services);
        var assembly = new FurionModuleComposition(services, options, seed?.Builder?.Configuration ?? FurionHostConfiguration.ResolveConfiguration(services), loggerFactory, plan, ranges, constructorCache, seed);
        services.TryAddSingleton<IFurionModuleSnapshot>(assembly.Snapshot);
        services.TryAddSingleton(assembly);
        return assembly;
    }

    /// <summary>
    /// 释放服务期已构造但未提交的模块实例
    /// </summary>
    /// <remarks>
    /// 释放异常不覆盖原始装配失败。
    /// </remarks>
    /// <param name="pending">当前失败模块实例，空表示没有</param>
    /// <param name="plan">装配计划</param>
    private static void ReleaseServicePhaseModules(IFurionModule? pending, FurionModulePlan plan)
    {
        if (pending is IDisposable pendingDisposable)
        {
            TryDispose(pendingDisposable);
        }

        for (var index = plan.Executors.Count - 1; index >= 0; index--)
        {
            if (plan.Executors[index].Instance is IDisposable disposable)
            {
                TryDispose(disposable);
            }
        }

        plan.Release();
    }

    /// <summary>
    /// 释放单个模块实例
    /// </summary>
    /// <param name="disposable">待释放实例</param>
    private static void TryDispose(IDisposable disposable)
    {
        try
        {
            disposable.Dispose();
        }
        catch
        {
        }
    }

    /// <summary>
    /// 让生存期索引换用最新的宿主服务集合
    /// </summary>
    /// <param name="services">当前持续累积的宿主服务集合</param>
    private static void ObserveHostServiceLifetimes(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ImplementationInstance is FurionHostServiceLifetimes lifetimes)
            {
                lifetimes.Observe(services);
            }
        }
    }

    /// <summary>
    /// 运行模块应用期
    /// </summary>
    /// <remarks>
    /// 装配失败也释放模块实例与构造缓存。
    /// 自重启拉起的新实例会等待旧实例退出，等待上限取环境变量。
    /// 应用期所有模块共用一份启动超时。
    /// </remarks>
    /// <param name="app">宿主 Web 应用</param>
    /// <exception cref="ArgumentNullException">宿主 Web 应用为空时抛出</exception>
    /// <exception cref="OperationCanceledException">等待旧实例退出期间宿主停机时抛出</exception>
    /// <exception cref="FurionModuleException">模块应用期装配失败时抛出</exception>
    public static void RunAppPhase(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        FurionRestartReadinessHost.SignalLaunched(app.Logger);

        var assembly = app.Services.GetRequiredService<FurionModuleComposition>();
        var hostLoggerFactory = app.Services.GetRequiredService<ILoggerFactory>();
        assembly.AttachHostLoggers(hostLoggerFactory);
        var moduleLogger = hostLoggerFactory.CreateLogger(FurionLogCategories.Modules);
        var moduleTimeProvider = app.Services.GetService<TimeProvider>() ?? TimeProvider.System;
        var moduleTimeout = assembly.Options.PluginHost.StartupTimeout;
        LogOrder(assembly.Options, moduleLogger, assembly.Plan.Steps);
        var appPhaseStart = moduleTimeProvider.GetTimestamp();

        TimeSpan RemainingBudget(string moduleName, string stage)
        {
            var remaining = moduleTimeout - moduleTimeProvider.GetElapsedTime(appPhaseStart);
            return remaining > TimeSpan.Zero
                ? remaining
                : throw FurionModuleException.TimedOut(moduleName, stage, moduleTimeout);
        }

        try
        {
            var hostPipeline = new FurionHostModulePipeline(app);
            foreach (var executor in assembly.Plan.Executors)
            {
                var context = new FurionModuleAppContext(null, hostPipeline, assembly.Options, hostLoggerFactory);
                GuardModule(executor.PluginId, executor.ModuleTypeName, nameof(IFurionModule.ConfigureApp), RemainingBudget(executor.ModuleTypeName, nameof(IFurionModule.ConfigureApp)), moduleLogger, moduleTimeProvider, () => executor.Instance.ConfigureApp(context));
            }

            var snapshot = app.Services.GetRequiredService<IFurionModuleSnapshot>();
            moduleLogger.LogDebug("Module assembly completed for {Count} module(s).", snapshot.GetModules().Count);
        }
        finally
        {
            assembly.Release();
        }

        app.Lifetime.ApplicationStopped.Register(assembly.Dispose);
        FurionRestartReadinessHost.SignalPrepared(app.Logger);
        WaitForPreviousInstanceExit(app);
    }

    /// <summary>
    /// 自重启拉起的新实例等待旧实例退出
    /// </summary>
    /// <remarks>
    /// 等待上限取自环境变量，并按插件停机上限抬高。
    /// 超时只记警告并继续启动，绑定失败会如实报错。
    /// 宿主停机令牌触发时中止等待并抛出取消异常。
    /// </remarks>
    /// <param name="app">宿主 Web 应用</param>
    private static void WaitForPreviousInstanceExit(WebApplication app)
    {
        var restartWaitMilliseconds = FurionHostLifecycle.ResolveRestartWaitMilliseconds(Environment.GetEnvironmentVariable);
        if (restartWaitMilliseconds <= 0)
        {
            return;
        }

        var shutdownTimeout = app.Services.GetService<IOptions<FurionOptions>>()?.Value.PluginHost.ShutdownTimeout
            ?? new FurionOptions().PluginHost.ShutdownTimeout;
        restartWaitMilliseconds = FurionHostLifecycle.ResolveRestartWaitBudget(restartWaitMilliseconds, shutdownTimeout);

        if (!FurionHostLifecycle.WaitForPreviousInstanceRelease(restartWaitMilliseconds, app.Lifetime.ApplicationStopping))
        {
            app.Logger.LogWarning(
                "The previous host instance did not exit within {Wait} ms; startup continues and the port may still be held.",
                restartWaitMilliseconds);
        }
    }

    /// <summary>
    /// 从服务集合解析已注册的时钟实例
    /// </summary>
    /// <remarks>
    /// 只认以实例注册的时钟，其余情况回退系统时钟。
    /// </remarks>
    /// <param name="services">服务集合</param>
    /// <returns>服务期守卫使用的时钟</returns>
    private static TimeProvider ResolveServicePhaseTimeProvider(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == typeof(TimeProvider) && descriptor.ImplementationInstance is TimeProvider timeProvider)
            {
                return timeProvider;
            }
        }

        return TimeProvider.System;
    }

    /// <summary>
    /// 限时执行一个模块装配步骤
    /// </summary>
    /// <param name="pluginId">模块归属插件标识，宿主模块为空</param>
    /// <param name="moduleName">模块类型名</param>
    /// <param name="stage">装配阶段</param>
    /// <param name="timeout">限时</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="action">装配动作</param>
    /// <exception cref="FurionModuleException">模块构造或装配超时、失败时抛出</exception>
    private static void GuardModule(string? pluginId, string moduleName, string stage, TimeSpan timeout, ILogger logger, TimeProvider timeProvider, Action action)
    {
        var owner = string.IsNullOrWhiteSpace(pluginId) ? FurionDefaults.BrainId : pluginId;
        var call = new FurionPluginGuardCall(owner, FurionDefaults.WatchdogModulePhase, timeout, logger, timeProvider, FlowExecutionContext: true);
        var outcome = FurionPluginWatchdog.GuardBlocking(action, call);
        switch (outcome.Status)
        {
            case FurionPluginGuardStatus.Completed:
                return;
            case FurionPluginGuardStatus.TimedOut:
                throw FurionModuleException.TimedOut(moduleName, stage, timeout);
        }

        if (outcome.Exception is FurionModuleException moduleException)
        {
            throw moduleException;
        }

        throw FurionModuleException.Failed(moduleName, stage, outcome.Exception);
    }

    /// <summary>
    /// 打印宿主侧装配顺序
    /// </summary>
    /// <remarks>
    /// 信息级输出模块数量汇总，调试级列出每个模块的简名与来源。
    /// </remarks>
    /// <param name="options">大脑配置</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="steps">装配步骤</param>
    private static void LogOrder(FurionOptions options, ILogger logger, IReadOnlyList<FurionModuleStep> steps)
    {
        if (!options.Modules.LogOrder || steps.Count == 0)
        {
            return;
        }

        var platformCount = steps.Count(static step => step.Source == FurionModuleSource.Platform);
        var hostCount = steps.Count(static step => step.Source == FurionModuleSource.Host);
        logger.LogInformation(
            "Host module order prepared: {Count} module(s) (platform {PlatformCount}, host {HostCount}).",
            steps.Count,
            platformCount,
            hostCount);

        if (!logger.IsEnabled(LogLevel.Debug))
        {
            return;
        }

        var lines = steps.Select(static step => FormattableString.Invariant($"{step.Index,2}. {FormatStep(step)}"));
        logger.LogDebug(
            "Host module assembly order:" + Environment.NewLine + "{Order}",
            string.Join(Environment.NewLine, lines));
    }

    /// <summary>
    /// 格式化单个装配步骤
    /// </summary>
    /// <remarks>
    /// 平台模块只输出类型简名，宿主与插件模块带 <c>host</c> 或 <c>plugin</c> 前缀。
    /// </remarks>
    /// <param name="step">装配步骤</param>
    /// <returns>带来源标注的模块类型简名</returns>
    private static string FormatStep(FurionModuleStep step)
    {
        var shortName = ShortModuleName(step.ModuleTypeName);
        return step.Source switch
        {
            FurionModuleSource.Platform => shortName,
            FurionModuleSource.Plugin => "plugin/" + step.PluginId + "/" + shortName,
            _ => "host/" + shortName
        };
    }

    /// <summary>
    /// 取模块类型简名
    /// </summary>
    /// <param name="moduleTypeName">模块类型全名</param>
    /// <returns>类型简名，无命名空间时原样返回</returns>
    private static string ShortModuleName(string moduleTypeName)
    {
        var dot = moduleTypeName.LastIndexOf('.');
        return dot >= 0 ? moduleTypeName[(dot + 1)..] : moduleTypeName;
    }
}
