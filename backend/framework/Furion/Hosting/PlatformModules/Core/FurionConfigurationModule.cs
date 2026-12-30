// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Frontend;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 运行时配置读写与落盘
/// </summary>
/// <remarks>
/// 文件方式下改动落盘，重启后恢复。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionStartupModule)])]
internal sealed class FurionConfigurationModule : IFurionModule
{
    /// <summary>
    /// 快照落盘的单写者锁
    /// </summary>
    private static readonly Lock s_persistSync = new();

    /// <summary>
    /// 快照代次号
    /// </summary>
    private static long s_persistGeneration;

    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;
        services.AddOptions<FurionConfigurationOptions>().Configure<IServiceProvider>(static (configured, serviceProvider) =>
        {
            if (serviceProvider.GetService<IConfiguration>()?.GetFurionConfiguration() is { } provider)
            {
                configured.ReplaceWith(provider.Options);
            }
        });
        services.TryAddSingleton(static serviceProvider => new FurionConfigurationReleaser(serviceProvider.GetRequiredService<FurionEventBus>(), serviceProvider.GetRequiredService<IFurionConfigurationWriter>(), serviceProvider.GetRequiredService<ILogger<FurionConfigurationReleaser>>()));
        services.TryAddSingleton<IFurionConfigurationStore>(static serviceProvider =>
        {
            var configuration = serviceProvider.GetService<IConfiguration>();
            var persistence = configuration?.GetFurionConfiguration()?.Options.Persistence ?? FurionConfigurationPersistence.File;
            if (persistence is FurionConfigurationPersistence.Memory)
            {
                return new FurionInMemoryConfigurationStore();
            }

            var environment = serviceProvider.GetRequiredService<IHostEnvironment>();
            var options = serviceProvider.GetRequiredService<FurionOptions>();
            return new FurionFileSystemConfigurationStore(
                environment,
                options,
                CreateProtectionProvider(environment, options, serviceProvider.GetService<ILogger<FurionFileSystemConfigurationStore>>(), serviceProvider.GetService<FurionProductionSafetyFacts>()),
                serviceProvider.GetService<ILogger<FurionFileSystemConfigurationStore>>(),
                ownsProtectionProvider: true);
        });
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var dynamicServices = app.ApplicationServices.GetRequiredService<FurionDynamicServiceRegistry>();
        var configuration = app.ApplicationServices.GetService<IConfiguration>();
        dynamicServices.Register(FurionDefaults.BrainId, new FurionPerConsumerRegistration(
            typeof(IFurionConfigurationWriter),
            consumer => new FurionConfigurationWriter(configuration, consumer.ConsumerPluginId, FurionDefaults.PluginsConfigurationSectionPrefix + consumer.ConsumerPluginId)));

        if (configuration?.GetFurionConfiguration() is { } provider && app.ApplicationServices.GetService<IFurionConfigurationStore>() is { } store)
        {
            _ = app.ApplicationServices.GetRequiredService<FurionConfigurationReleaser>();
            _ = app.ApplicationServices.GetRequiredService<FurionFrontendScriptReleaser>();
            var logger = app.ApplicationServices.GetService<ILogger<FurionConfigurationModule>>() ?? NullLogger<FurionConfigurationModule>.Instance;
            provider.UseLogger(logger);
            Restore(provider, store, logger);
            var reloadRegistration = ChangeToken.OnChange(configuration.GetReloadToken, () => Persist(provider, store, logger));
            app.ApplicationServices.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(reloadRegistration.Dispose);
        }
    }

    /// <summary>
    /// 创建大脑数据目录的数据保护提供程序
    /// </summary>
    /// <remarks>
    /// 密钥环随数据目录一起迁移，迁移后仍能解密已落盘的机密值。
    /// 密钥环独立于宿主默认数据保护密钥环。
    /// 目录不可写时退回进程内临时密钥环，宿主照常启动，机密值重启后无法还原。
    /// </remarks>
    /// <param name="environment">宿主环境</param>
    /// <param name="options">大脑配置</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="facts">安全事实容器，默认空，空时不记录退化状态</param>
    /// <returns>配置机密专用的数据保护提供程序</returns>
    private static IDataProtectionProvider CreateProtectionProvider(IHostEnvironment environment, FurionOptions options, ILogger? logger, FurionProductionSafetyFacts? facts = null)
    {
        var keyDirectory = Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, "dp-keys");
        try
        {
            Directory.CreateDirectory(keyDirectory);
            return DataProtectionProvider.Create(new DirectoryInfo(keyDirectory), static configure => configure.SetApplicationName("Furion.Configuration"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(exception, "The configuration key ring directory '{Directory}' is not writable; secret configuration values fall back to an in-process key ring and cannot be restored after a restart.", keyDirectory);
            facts?.MarkConfigurationKeysEphemeral();
            return new EphemeralDataProtectionProvider();
        }
    }

    /// <summary>
    /// 按存储里的副本恢复运行时配置
    /// </summary>
    /// <remarks>
    /// 全部条目一次恢复并只触发一次重载。
    /// 整份快照中有一条无效条目时整份不应用并让启动失败，记录错误日志。
    /// 修复或移除快照后重启。
    /// </remarks>
    /// <param name="provider">运行时配置提供程序</param>
    /// <param name="store">运行时配置存储驱动</param>
    /// <param name="logger">日志记录器，默认空，空时静默</param>
    /// <exception cref="FurionConfigurationException">快照包含无效条目时抛出</exception>
    internal static void Restore(FurionConfigurationProvider provider, IFurionConfigurationStore store, ILogger? logger = null)
    {
        var entries = store.Load();
        if (entries.Count == 0)
        {
            return;
        }

        try
        {
            _ = provider.RestoreEntries(entries);
        }
        catch (FurionConfigurationException exception)
        {
            logger?.LogError(exception, "The persisted configuration snapshot was rejected because it contains an invalid entry. The host refuses to start instead of serving with a partially restored snapshot; fix or remove the snapshot and restart.");
            throw;
        }
    }

    /// <summary>
    /// 把运行时配置的当前快照写入存储
    /// </summary>
    /// <remarks>
    /// 并发写入不会用旧快照覆盖新快照。
    /// 写入失败只记警告日志，异常不外抛。
    /// </remarks>
    /// <param name="provider">运行时配置提供程序</param>
    /// <param name="store">运行时配置存储驱动</param>
    /// <param name="logger">日志记录器</param>
    internal static void Persist(FurionConfigurationProvider provider, IFurionConfigurationStore store, ILogger logger)
    {
        lock (s_persistSync)
        {
            var snapshot = provider.Snapshot();
            var entries = new List<FurionConfigurationStoredEntry>(snapshot.Count);
            foreach (var pair in snapshot)
            {
                var isSecret = provider.IsMarkedSecret(pair.Key) || FurionConfigurationProvider.IsSecretKey(pair.Key);
                entries.Add(new FurionConfigurationStoredEntry(pair.Key, pair.Value, isSecret));
            }

            var generation = ++s_persistGeneration;
            try
            {
                store.Save(entries, generation);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to persist the runtime configuration snapshot to the store.");
            }
        }
    }
}
