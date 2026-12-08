// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Health;

/// <summary>
/// 按插件登记自带健康检查项的注册表
/// </summary>
/// <remarks>
/// 登记插件入口程序集里的 <see cref="IHealthCheck" /> 类型。
/// 插件停用时移除这个插件的全部登记。
/// </remarks>
/// <param name="logger">日志记录器，为空时使用空记录器，默认空</param>
/// <param name="options">大脑配置，空时用默认构造与释放限时，默认空</param>
/// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
internal sealed class FurionPluginHealthCheckRegistry(
    ILogger<FurionPluginHealthCheckRegistry>? logger = null,
    FurionOptions? options = null,
    TimeProvider? timeProvider = null)
{
    /// <summary>
    /// 健康检查项类名需要剥离的后缀
    /// </summary>
    private const string HealthCheckSuffix = "HealthCheck";

    /// <summary>
    /// 单个插件允许登记的健康检查项上限
    /// </summary>
    private const int MaxChecksPerPlugin = 64;

    /// <summary>
    /// 按插件分桶的健康检查项
    /// </summary>
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, Entry>> _checks =
        new(StringComparer.Ordinal);

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginHealthCheckRegistry> _logger =
        logger ?? NullLogger<FurionPluginHealthCheckRegistry>.Instance;

    /// <summary>
    /// 插件全部检查项构造的总限时
    /// </summary>
    private readonly TimeSpan _activationTimeout =
        options?.PluginHost.StartupTimeout ?? FurionDefaults.PluginStartupTimeout;

    /// <summary>
    /// 单个检查项释放的限时
    /// </summary>
    private readonly TimeSpan _disposeTimeout =
        options?.PluginHost.ShutdownTimeout ?? FurionDefaults.PluginShutdownTimeout;

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 登记插件提供的全部健康检查项
    /// </summary>
    /// <remarks>
    /// 重复登记时旧检查项被替换。
    /// 单个检查项构造抛错或超时未完成时只记警告并跳过，不影响其余检查项与插件激活。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assembly">插件入口程序集</param>
    /// <param name="services">插件服务提供器，构造检查项</param>
    /// <param name="resources">插件资源桶，检查项可释放时必传，纯检查项可为空</param>
    /// <exception cref="ArgumentNullException">插件标识、程序集或服务提供器为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="InvalidOperationException">检查项可释放但未提供资源桶时抛出</exception>
    public void RegisterPlugin(string pluginId, Assembly assembly, IServiceProvider services,
        IFurionPluginResourceLedger? resources)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(services);

        var bucket = new ConcurrentDictionary<string, Entry>(StringComparer.Ordinal);
        var deadline = _timeProvider.GetUtcNow() + _activationTimeout;
        foreach (var type in EnumerateCheckTypes(assembly))
        {
            var remaining = deadline - _timeProvider.GetUtcNow();
            if (remaining <= TimeSpan.Zero || bucket.Count >= MaxChecksPerPlugin)
            {
                _logger.LogWarning(
                    "Health checks of plugin {PluginId} exceeded the {Timeout}s activation budget or the {Limit} check limit; the remaining checks were skipped.",
                    pluginId, _activationTimeout.TotalSeconds, MaxChecksPerPlugin);
                break;
            }

            var name = BuildName(pluginId, type);

            if (resources is null && (typeof(IAsyncDisposable).IsAssignableFrom(type) ||
                                      typeof(IDisposable).IsAssignableFrom(type)))
            {
                throw new InvalidOperationException(
                    $"Health check {name} of plugin {pluginId} holds disposable resources but no plugin resource bucket was provided.");
            }

            var admission = new FurionHealthCheckAdmission();
            var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogActivationPhase, remaining, _logger,
                _timeProvider);
            var outcome = FurionPluginWatchdog.GuardBlocking(() =>
            {
                if (ActivatorUtilities.CreateInstance(services, type) is not IHealthCheck instance)
                {
                    return;
                }

                if (admission.TryAdmit(instance))
                {
                    return;
                }

                DisposeUnregisteredCheck(instance, pluginId);
            }, call);

            if (outcome.Status != FurionPluginGuardStatus.Completed)
            {
                if (admission.TryAbandon() is { } abandoned)
                {
                    DisposeUnregisteredCheck(abandoned, pluginId);
                }

                if (outcome.Exception is { } activationFault)
                {
                    _logger.LogWarning(activationFault,
                        "Health check {CheckName} of plugin {PluginId} could not be created and was skipped.", name,
                        pluginId);
                }

                continue;
            }

            var created = admission.Admitted;
            if (created is null)
            {
                continue;
            }

            resources?.Register(created);

            if (!bucket.TryAdd(name, new Entry(name, created)))
            {
                _logger.LogWarning(
                    "Health check name {CheckName} of plugin {PluginId} is defined more than once; the later type overrides the earlier one. Use distinct type names to keep both checks.",
                    name, pluginId);
                bucket[name] = new Entry(name, created);
            }
        }

        if (bucket.IsEmpty)
        {
            _checks.TryRemove(pluginId, out _);
        }
        else
        {
            _checks[pluginId] = bucket;
        }
    }

    /// <summary>
    /// 限时释放未被登记的检查项实例
    /// </summary>
    /// <remarks>
    /// 释放异常与超时只记日志，不向调用方抛出。
    /// </remarks>
    /// <param name="instance">检查项实例</param>
    /// <param name="pluginId">归属插件标识</param>
    private void DisposeUnregisteredCheck(IHealthCheck instance, string pluginId)
    {
        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase, _disposeTimeout, _logger, _timeProvider);
        _ = Task.Run(async () =>
        {
            try
            {
                _ = await FurionPluginWatchdog.DisposeResourceAsync(instance, call).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Disposing an unregistered health check of plugin {PluginId} failed; the plugin registration continues.", pluginId);
            }
        });
    }

    /// <summary>
    /// 摘除插件的全部健康检查项索引
    /// </summary>
    /// <remarks>
    /// 可释放检查项由插件资源桶统一释放。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    public void RemovePlugin(string pluginId) => _checks.TryRemove(pluginId, out _);

    /// <summary>
    /// 读取插件健康检查项快照
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>检查项快照，插件无自检时为空集合</returns>
    public IReadOnlyList<Entry> Snapshot(string pluginId) =>
        _checks.TryGetValue(pluginId, out var bucket)
            ? bucket.Values.ToArray()
            : [];

    /// <summary>
    /// 枚举程序集中的健康检查类型
    /// </summary>
    /// <param name="assembly">插件入口程序集</param>
    /// <returns>公共、非抽象的 <see cref="IHealthCheck" /> 实现类型</returns>
    private static IEnumerable<Type> EnumerateCheckTypes(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(static type => type is not null).ToArray()!;
        }

        return types.Where(static type =>
            type is { IsClass: true, IsAbstract: false, IsPublic: true } &&
            typeof(IHealthCheck).IsAssignableFrom(type));
    }

    /// <summary>
    /// 构造检查项全名
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="type">检查项类型</param>
    /// <returns>插件标识加检查项名的全名</returns>
    private static string BuildName(string pluginId, Type type)
    {
        var shortName = type.Name.EndsWith(HealthCheckSuffix, StringComparison.Ordinal) &&
                        type.Name.Length > HealthCheckSuffix.Length
            ? type.Name[..^HealthCheckSuffix.Length]
            : type.Name;
        return $"{pluginId}/{shortName}";
    }

    /// <summary>
    /// 健康检查项登记条目
    /// </summary>
    /// <param name="Name">检查项全名</param>
    /// <param name="Check">检查项实例</param>
    internal sealed record Entry(string Name, IHealthCheck Check);
}
