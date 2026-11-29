// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 运行时配置的写入入口
/// </summary>
/// <remarks>
/// 写入的键拼在作用域节路径下。
/// 运行时配置源未挂载时写入抛 <see cref="FurionConfigurationException" />。
/// </remarks>
internal sealed class FurionConfigurationWriter : IFurionConfigurationWriter
{
    /// <summary>
    /// 宿主配置
    /// </summary>
    private readonly IConfiguration? _configuration;

    /// <summary>
    /// 写入作用域节路径
    /// </summary>
    private readonly string _scope;

    /// <summary>
    /// 初始化运行时配置写面
    /// </summary>
    /// <param name="configuration">宿主配置，可为空</param>
    /// <param name="pluginId">调用方插件标识，写进配置变更日志</param>
    /// <param name="scope">写入作用域节路径，空表示根节</param>
    /// <exception cref="ArgumentNullException">插件标识或作用域节路径为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionConfigurationWriter(IConfiguration? configuration, string pluginId, string scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(scope);
        _configuration = configuration;
        PluginId = pluginId;
        _scope = scope;
    }

    /// <inheritdoc />
    public string PluginId { get; }

    /// <inheritdoc />
    public bool IsAvailable => Provider is not null;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">配置键为空时抛出</exception>
    /// <exception cref="ArgumentException">配置键为空或只含空白时抛出</exception>
    public async Task<bool> SetAsync(string key, string? value, bool isSecret = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(false);
        return RequireProvider().Set(Combine(key), value, PluginId, isSecret);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">配置键为空时抛出</exception>
    /// <exception cref="ArgumentException">配置键为空或只含空白时抛出</exception>
    public async Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(false);
        return RequireProvider().Remove(Combine(key), PluginId);
    }

    /// <inheritdoc />
    public async Task<int> RemoveSectionAsync(string? section = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(false);
        return RequireProvider().RemoveSection(Combine(section), PluginId);
    }

    /// <inheritdoc />
    public async Task<int> ReplaceSectionAsync(string? section, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(false);
        return RequireProvider().ReplaceSection(Combine(section), values, PluginId);
    }

    /// <inheritdoc />
    public async Task<int> ReplaceSectionWithSecretsAsync(string? section, IReadOnlyDictionary<string, string?> values, IReadOnlyCollection<string> secretKeys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(secretKeys);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(false);
        return RequireProvider().ReplaceSection(Combine(section), values, PluginId, secretKeys);
    }

    /// <summary>
    /// 解析宿主运行时配置提供程序
    /// </summary>
    /// <returns>运行时配置提供程序，未挂载时为空</returns>
    private FurionConfigurationProvider? Provider => _configuration?.GetFurionConfiguration();

    /// <summary>
    /// 要求宿主已挂载运行时配置源
    /// </summary>
    /// <returns>运行时配置提供程序</returns>
    /// <exception cref="FurionConfigurationException">运行时配置源未挂载时抛出</exception>
    private FurionConfigurationProvider RequireProvider() => Provider ?? throw FurionConfigurationException.Unavailable("The Furion settings configuration source is not mounted. Call IConfigurationBuilder.AddFurionConfiguration() first.");

    /// <summary>
    /// 拼接作用域节路径与相对键
    /// </summary>
    /// <param name="key">相对键，可为空</param>
    /// <returns>配置键全路径</returns>
    private string Combine(string? key) => FurionConfigurationProvider.Combine(_scope, key);
}
