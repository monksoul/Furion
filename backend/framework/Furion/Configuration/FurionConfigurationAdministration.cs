// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;

namespace Furion.Configuration;

/// <summary>
/// 全局运行时配置管理面的实现
/// </summary>
/// <param name="configuration">宿主配置，可为空</param>
/// <param name="logger">日志记录器，默认空时不记录敏感读取留痕</param>
internal sealed class FurionConfigurationAdministration(IConfiguration? configuration, ILogger? logger = null) : IFurionConfigurationAdministration
{
    /// <inheritdoc />
    public bool IsAvailable => Provider is not null;

    /// <inheritdoc />
    public FurionConfigurationPersistence Persistence => Provider?.Options.Persistence ?? FurionConfigurationPersistence.File;

    /// <inheritdoc />
    /// <exception cref="FurionConfigurationException">节路径非法时抛出</exception>
    public Task<IReadOnlyList<FurionConfigurationEntry>> InspectAsync(string? section = null, CancellationToken cancellationToken = default)
    {
        var scope = NormalizeSection(section);
        if (configuration is not IConfigurationRoot root)
        {
            return Task.FromResult<IReadOnlyList<FurionConfigurationEntry>>([]);
        }

        var runtime = root.Providers.OfType<FurionConfigurationProvider>().LastOrDefault();
        var providers = root.Providers.ToArray();
        var entries = new List<FurionConfigurationEntry>();
        for (var order = 0; order < providers.Length; order++)
        {
            foreach (var key in EnumerateKeys(providers[order], scope))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!FurionConfigurationProvider.IsInSection(key, scope) || !providers[order].TryGet(key, out var value))
                {
                    continue;
                }

                var secret = FurionConfigurationSecretClassifier.IsSecret(
                    key,
                    value,
                    runtime is not null && runtime.IsMarkedSecret(key));
                entries.Add(new FurionConfigurationEntry(
                    key,
                    secret ? null : value,
                    secret,
                    value is not null,
                    IsOverridden(providers, order, key),
                    providers[order].GetType().Name,
                    ResolveOrigin(providers[order])));
            }
        }

        var secretCount = entries.Count(static entry => entry.IsSecret);
        if (secretCount > 0)
        {
            logger?.LogInformation("Configuration inspected (action={Action}, section={Section}, maskedSecretKeyCount={SecretKeyCount}).",
                FurionSecurityAudit.ConfigurationInspectAction,
                FurionSecurityAudit.Sanitize(string.IsNullOrWhiteSpace(scope) ? "(all)" : scope),
                secretCount);
        }

        return Task.FromResult<IReadOnlyList<FurionConfigurationEntry>>(entries);
    }

    /// <inheritdoc />
    public Task<bool> SetAsync(string key, string? value, bool isSecret = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        FurionConfigurationProvider.ValidateKey(key);
        if (FurionConfigurationProvider.IsProtectedKey(key))
        {
            throw FurionConfigurationException.ProtectedKey(
                $"Configuration key '{key}' is protected and cannot be changed at runtime; set it in the configuration files and restart the host.");
        }

        var provider = Provider ?? throw FurionConfigurationException.Unavailable("The runtime configuration source is not mounted.");
        var secret = isSecret || FurionConfigurationProvider.IsSecretKey(key);
        return Task.FromResult(provider.Set(key, value, FurionDefaults.BrainId, secret));
    }

    /// <summary>
    /// 运行时配置提供程序
    /// </summary>
    /// <returns>运行时配置提供程序，未挂载时为空</returns>
    private FurionConfigurationProvider? Provider => configuration?.GetFurionConfiguration();

    /// <summary>
    /// 判断键是否被更靠后的提供程序覆盖
    /// </summary>
    /// <param name="providers">提供程序清单</param>
    /// <param name="order">当前提供程序的生效顺序</param>
    /// <param name="key">配置键全路径</param>
    /// <returns>更靠后的提供程序也提供这个键时为真</returns>
    private static bool IsOverridden(IList<IConfigurationProvider> providers, int order, string key)
    {
        for (var i = order + 1; i < providers.Count; i++)
        {
            if (providers[i].TryGet(key, out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 规范化节路径
    /// </summary>
    /// <param name="section">节路径，传空表示根节</param>
    /// <returns>规范化后的节路径</returns>
    /// <exception cref="FurionConfigurationException">节路径非法或只含空白时抛出</exception>
    private static string NormalizeSection(string? section)
    {
        if (string.IsNullOrEmpty(section))
        {
            return string.Empty;
        }

        try
        {
            return FurionConfigurationProvider.NormalizeSection(section);
        }
        catch (ArgumentException)
        {
            throw FurionConfigurationException.InvalidKey(
                "Configuration section '" + FurionSecurityAudit.Sanitize(section) + "' is invalid.");
        }
    }

    /// <summary>
    /// 枚举提供程序在指定节下的全部键
    /// </summary>
    /// <param name="provider">配置提供程序</param>
    /// <param name="scope">节路径，空表示根节</param>
    /// <returns>键全路径清单，含节路径本身</returns>
    private static IEnumerable<string> EnumerateKeys(IConfigurationProvider provider, string scope)
    {
        var pending = new Stack<string?>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (scope.Length > 0)
        {
            _ = visited.Add(scope);
            yield return scope;
        }

        pending.Push(scope.Length == 0 ? null : scope);
        while (pending.Count > 0)
        {
            var parent = pending.Pop();
            foreach (var child in provider.GetChildKeys([], parent))
            {
                var key = FurionConfigurationProvider.Combine(parent ?? string.Empty, child);
                if (visited.Add(key))
                {
                    pending.Push(key);
                    yield return key;
                }
            }
        }
    }

    /// <summary>
    /// 解析提供程序来源定位
    /// </summary>
    /// <param name="provider">配置提供程序</param>
    /// <returns>文件物理路径或来源短名</returns>
    private static string ResolveOrigin(IConfigurationProvider provider)
    {
        if (provider is FileConfigurationProvider file)
        {
            var info = file.Source.FileProvider!.GetFileInfo(file.Source.Path!);
            return info.Exists ? info.PhysicalPath! : file.Source.Path!;
        }

        return provider switch
        {
            CommandLineConfigurationProvider => "CommandLine",
            EnvironmentVariablesConfigurationProvider => "EnvironmentVariables",
            MemoryConfigurationProvider => "Memory",
            FurionConfigurationProvider => "FurionRuntime",
            _ => provider.GetType().Name
        };
    }
}
