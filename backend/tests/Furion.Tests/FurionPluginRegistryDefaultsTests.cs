// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心接口默认实现测试
/// </summary>
/// <remarks>
/// 最小实现只覆写必需成员，其余走默认实现。
/// 默认写操作与未装配的观测能力一律抛 NotSupportedException，不静默返回空。
/// </remarks>
public sealed class FurionPluginRegistryDefaultsTests
{
    /// <summary>
    /// 验证最小实现仍可装载，未实现的生命周期写操作显式拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_MinimalImplementation_GuardSurfacesThrow(CancellationToken cancellationToken)
    {
        IFurionPluginRegistry registry = new MinimalRegistry();

        await registry.InitializeAsync(cancellationToken);

        await Assert.That(registry.Installed).IsEmpty();
        await Assert.That(registry.FindDependencyOptions("consumer", "provider")).IsNull();
        var exception = (await Assert.That(() => registry.ProvisionLicenseAsync("demo", "license", cancellationToken)).ThrowsExactly<NotSupportedException>())!;
        await Assert.That(exception.Message).IsEqualTo("The test registry does not support license provisioning.");
    }

    /// <summary>
    /// 验证观测与信任能力不挂在生命周期接口上，只有管理面才组合它们
    /// </summary>
    /// <remarks>
    /// 生命周期接口只放注册中心真正具备的能力，观测与信任各占一个独立契约。
    /// </remarks>
    [Test]
    public async Task ObservationAndTrust_AreSeparateFromLifecycleSurface()
    {
        await Assert.That(typeof(IFurionPluginLifecycleAdministration).GetMethod("GetHealthAsync")).IsNull();
        await Assert.That(typeof(IFurionPluginLifecycleAdministration).GetMethod("CheckHealthAsync")).IsNull();
        await Assert.That(typeof(IFurionPluginLifecycleAdministration).GetProperty("UnloadResidues")).IsNull();
        await Assert.That(typeof(IFurionPluginLifecycleAdministration).GetProperty("TrustedAuthors")).IsNull();
        await Assert.That(typeof(IFurionPluginRuntimeObservationAdministration).GetMethod("GetHealthAsync")).IsNotNull();
        await Assert.That(typeof(IFurionPluginRuntimeObservationAdministration).GetMethod("CheckHealthAsync")).IsNotNull();
        await Assert.That(typeof(IFurionPluginTrustAdministration).GetProperty("TrustedAuthors")).IsNotNull();
        await Assert.That(typeof(IFurionPluginAdministration).GetInterfaces()).Contains(typeof(IFurionPluginRuntimeObservationAdministration));
        await Assert.That(typeof(IFurionPluginAdministration).GetInterfaces()).Contains(typeof(IFurionPluginTrustAdministration));
    }

    /// <summary>
    /// 只实现必需成员的最小注册中心假件
    /// </summary>
    /// <remarks>
    /// 只实现生命周期必需成员，写操作与观测能力走默认实现。
    /// 验证默认行为不依赖额外实现。
    /// </remarks>
    private sealed class MinimalRegistry : IFurionPluginRegistry
    {
        /// <inheritdoc />
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => [];

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => false;

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => null;

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => [];

        /// <inheritdoc />
        public bool IsActive(string pluginId) => false;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        IReadOnlyList<FurionPluginCleanupDeadLetter> IFurionPluginQuery.AbandonedCleanups => throw new NotSupportedException("The test registry does not expose cleanup dead letters.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetPublicPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose public prefixes.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetFrontendPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose frontend prefixes.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.UpgradeAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support upgrades.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.ReloadAsync(string pluginId, FurionReloadOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support reloads.");

        /// <inheritdoc />
        Task IFurionPluginLifecycleOperations.ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support license provisioning.");
    }
}
