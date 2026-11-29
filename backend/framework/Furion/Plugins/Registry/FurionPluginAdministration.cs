// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Plugins.Residue;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件管理接口的宿主实现
/// </summary>
/// <remarks>
/// 未装配健康或残留能力时查询返回空。
/// </remarks>
/// <param name="registry">插件注册中心</param>
/// <param name="health">插件健康查询服务，默认空</param>
/// <param name="residue">卸载残留诊断器，默认空</param>
/// <param name="trustStore">作者受信库，默认空</param>
internal sealed class FurionPluginAdministration(IFurionPluginRegistry registry, FurionPluginHealthQuery? health = null, FurionPluginResidueDiagnoser? residue = null, IFurionPackageTrustStore? trustStore = null) : IFurionPluginAdministration
{
    /// <inheritdoc />
    public IReadOnlyList<FurionPluginRecord> Installed => registry.Installed;

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginRecord> Running => registry.Running;

    /// <inheritdoc />
    public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => registry.PendingRestarts;

    /// <inheritdoc />
    public IReadOnlyList<string> PendingCleanup => registry.PendingCleanup;

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginCleanupDeadLetter> AbandonedCleanups => registry.AbandonedCleanups;

    /// <inheritdoc />
    public bool IsInstalled(string pluginId) => registry.IsInstalled(pluginId);

    /// <inheritdoc />
    public bool IsActive(string pluginId) => registry.IsActive(pluginId);

    /// <inheritdoc />
    public FurionPluginRecord? Find(string pluginId) => registry.FindActive(pluginId);

    /// <inheritdoc />
    public string GetPublicPrefix(string pluginId) => registry.GetPublicPrefix(pluginId);

    /// <inheritdoc />
    public string GetFrontendPrefix(string pluginId) => registry.GetFrontendPrefix(pluginId);

    /// <inheritdoc />
    public IReadOnlyList<string> FindDependents(string pluginId) => registry.FindDependents(pluginId);

    /// <inheritdoc />
    public Task<FurionPluginResidueReport?> GetUnloadResidueAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(residue?.Find(pluginId));
    }

    /// <inheritdoc />
    public Task<FurionPluginHealthReport?> GetHealthAsync(string pluginId, CancellationToken cancellationToken = default) =>
        health?.GetHealthAsync(pluginId, cancellationToken)
        ?? EmptyAfterCancellation(static () => Task.FromResult<FurionPluginHealthReport?>(null), cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginHealthReport>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
        health?.CheckHealthAsync(cancellationToken)
        ?? EmptyAfterCancellation(static () => Task.FromResult<IReadOnlyList<FurionPluginHealthReport>>([]), cancellationToken);

    /// <summary>
    /// 未装配对应能力时返回空结果
    /// </summary>
    /// <typeparam name="T">结果类型</typeparam>
    /// <param name="empty">空结果工厂</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>空结果任务</returns>
    /// <exception cref="OperationCanceledException">取消令牌已请求取消时抛出</exception>
    private static Task<T> EmptyAfterCancellation<T>(Func<Task<T>> empty, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return empty();
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginResidueReport> UnloadResidues => residue?.Reports ?? [];

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) => registry.InitializeAsync(cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options = null, CancellationToken cancellationToken = default) => registry.InstallAsync(package, options, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> UpgradeAsync(Stream package, FurionInstallOptions? options = null, CancellationToken cancellationToken = default) => registry.UpgradeAsync(package, options, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => registry.UninstallAsync(pluginId, options, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => registry.EnableAsync(pluginId, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => registry.DisableAsync(pluginId, options, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> ReloadAsync(string pluginId, FurionReloadOptions? options = null, CancellationToken cancellationToken = default) => registry.ReloadAsync(pluginId, options, cancellationToken);

    /// <inheritdoc />
    public Task ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken = default) => registry.ProvisionLicenseAsync(pluginId, licenseDocument, cancellationToken);

    /// <inheritdoc />
    public IReadOnlyList<FurionAuthorTrustEntry> TrustedAuthors => trustStore?.Entries ?? [];

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">宿主未装配受信作者公钥指纹库时抛出</exception>
    public Task ApproveAuthorAsync(string fingerprint, string? label = null, string? approvedBy = null, CancellationToken cancellationToken = default) =>
        trustStore?.AddAsync(fingerprint, label, approvedBy, cancellationToken) ?? throw new NotSupportedException("The package author trust store is not registered on this host.");

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">宿主未装配受信作者公钥指纹库时抛出</exception>
    public Task RevokeAuthorAsync(string fingerprint, CancellationToken cancellationToken = default) =>
        trustStore?.RemoveAsync(fingerprint, cancellationToken) ?? throw new NotSupportedException("The package author trust store is not registered on this host.");
}
