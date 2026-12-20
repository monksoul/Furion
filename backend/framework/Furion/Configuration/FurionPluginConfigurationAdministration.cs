// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 插件配置节的 JSON 文档管理面的实现
/// </summary>
/// <param name="configuration">宿主配置，可为空</param>
/// <param name="logger">日志记录器，默认空时不记录敏感读取留痕</param>
internal sealed class FurionPluginConfigurationAdministration(IConfiguration? configuration, ILogger? logger = null)
    : IFurionPluginConfigurationAdministration
{
    /// <inheritdoc />
    public bool IsAvailable => Provider is not null;

    /// <inheritdoc />
    public FurionConfigurationPersistence Persistence => Provider?.Options.Persistence ?? FurionConfigurationPersistence.File;

    /// <inheritdoc />
    public Task<FurionPluginConfigurationDocument> ReadAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        cancellationToken.ThrowIfCancellationRequested();
        var section = FurionDefaults.PluginsConfigurationSectionPrefix + pluginId;
        var runtime = Provider;
        var leaves = new List<FurionPluginConfigurationLeaf>();
        var secretKeys = new List<string>();
        if (configuration is not null)
        {
            Collect(configuration.GetSection(section), section, string.Empty, runtime, leaves, secretKeys, cancellationToken);
        }

        secretKeys.Sort(StringComparer.OrdinalIgnoreCase);
        if (secretKeys.Count > 0)
        {
            logger?.LogInformation("Plugin configuration inspected (action={Action}, pluginId={PluginId}, maskedSecretKeyCount={SecretKeyCount}).",
                FurionSecurityAudit.ConfigurationInspectAction,
                FurionSecurityAudit.Sanitize(pluginId),
                secretKeys.Count);
        }

        return Task.FromResult(new FurionPluginConfigurationDocument(pluginId, FurionPluginConfigurationJson.Build(leaves), secretKeys));
    }

    /// <inheritdoc />
    public Task<int> WriteAsync(string pluginId, string json, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        cancellationToken.ThrowIfCancellationRequested();
        var provider = Provider ?? throw FurionConfigurationException.Unavailable("The Furion settings configuration source is not mounted. Call IConfigurationBuilder.AddFurionConfiguration() first.");
        var section = FurionDefaults.PluginsConfigurationSectionPrefix + pluginId;
        var parsed = FurionPluginConfigurationJson.Parse(json);
        var secretKeys = new List<string>();
        foreach (var pair in provider.Snapshot())
        {
            if (pair.Key.Length <= section.Length || !FurionConfigurationProvider.IsInSection(pair.Key, section) ||
                !provider.IsMarkedSecret(pair.Key))
            {
                continue;
            }

            secretKeys.Add(pair.Key[(section.Length + 1)..]);
        }

        var leaves = parsed
            .Select(leaf => leaf.IsNullLiteral && !Exists(FurionConfigurationProvider.Combine(section, leaf.Key))
                ? leaf
                : leaf with { IsNullLiteral = false })
            .ToArray();
        return Task.FromResult(provider.ReplaceSectionKeeping(section, leaves, FurionDefaults.BrainId, secretKeys));
    }

    /// <summary>
    /// 判断配置链上是否已有这个键
    /// </summary>
    /// <param name="path">配置键全路径</param>
    /// <returns>配置链上已有这个键时为真</returns>
    private bool Exists(string path) => configuration is not null && configuration.GetSection(path).Exists();

    /// <summary>
    /// 逐层收集插件配置节里的叶子键值
    /// </summary>
    /// <remarks>
    /// 同时带值与子节的键只收子节。
    /// </remarks>
    /// <param name="current">当前配置节</param>
    /// <param name="section">插件配置节全路径</param>
    /// <param name="relative">当前层相对插件配置节的键前缀</param>
    /// <param name="runtime">运行时配置提供程序，可为空</param>
    /// <param name="leaves">收集到的叶子键值</param>
    /// <param name="secretKeys">收集到的机密键</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static void Collect(
        IConfigurationSection current,
        string section,
        string relative,
        FurionConfigurationProvider? runtime,
        List<FurionPluginConfigurationLeaf> leaves,
        List<string> secretKeys,
        CancellationToken cancellationToken)
    {
        foreach (var child in current.GetChildren())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = FurionConfigurationProvider.Combine(relative, child.Key);
            var children = child.GetChildren().ToArray();
            if (children.Length > 0)
            {
                Collect(child, section, key, runtime, leaves, secretKeys, cancellationToken);
                continue;
            }

            var path = FurionConfigurationProvider.Combine(section, key);
            var secret = FurionConfigurationSecretClassifier.IsSecret(
                path,
                child.Value,
                runtime is not null && runtime.IsMarkedSecret(path));
            leaves.Add(new FurionPluginConfigurationLeaf(
                key,
                secret ? null : child.Value,
                IsNullLiteral: !secret && child.Value is null));
            if (secret)
            {
                secretKeys.Add(key);
            }
        }
    }

    /// <summary>
    /// 运行时配置提供程序
    /// </summary>
    /// <returns>运行时配置提供程序，未挂载时为空</returns>
    private FurionConfigurationProvider? Provider => configuration?.GetFurionConfiguration();
}
