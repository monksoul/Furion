// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Runtime;

namespace Furion.Plugins.Scope;

/// <summary>
/// 插件启动和停止时拿到的上下文
/// </summary>
/// <remarks>
/// 程序集装载由内核按清单统一处理，本上下文不提供。
/// </remarks>
internal sealed class FurionPluginContext : IFurionPluginContext
{
    /// <summary>
    /// 创建插件上下文
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <param name="services">服务提供器</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="eventBus">归属事件总线</param>
    /// <param name="environment">插件环境</param>
    /// <param name="resources">受管可释放资源集合，默认空，为空时新建</param>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    public FurionPluginContext(
        FurionPluginManifest manifest,
        IServiceProvider services,
        ILogger logger,
        IFurionEventBus eventBus,
        IFurionPluginEnvironment environment,
        FurionPluginResourceLedger? resources = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(environment);
        Manifest = manifest;
        Services = services;
        Logger = logger;
        EventBus = eventBus;
        Environment = environment;
        var timeProvider = services.GetService<TimeProvider>() ?? TimeProvider.System;
        var disposeTimeout = services.GetService<FurionOptions>()?.PluginHost.ShutdownTimeout ?? FurionDefaults.PluginShutdownTimeout;
        Resources = resources ?? new FurionPluginResourceLedger(logger, disposeTimeout, environment.PluginId, timeProvider);
    }

    /// <inheritdoc />
    public string PluginId => Environment.PluginId;

    /// <inheritdoc />
    public FurionPluginManifest Manifest { get; }

    /// <inheritdoc />
    public IFurionPluginEnvironment Environment { get; }

    /// <inheritdoc />
    public IServiceProvider Services { get; }

    /// <inheritdoc />
    public ILogger Logger { get; }

    /// <inheritdoc />
    public IFurionEventBus EventBus { get; }

    /// <inheritdoc />
    public IFurionPluginResourceLedger Resources { get; }
}
