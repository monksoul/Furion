// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 管理面契约归属的测试
/// </summary>
public sealed class FurionPluginAdministrationBoundaryTests
{
    /// <summary>
    /// 声明过的管理面契约对别的插件受保护
    /// </summary>
    [Test]
    public async Task DeclaredAdministrationContract_IsProtectedFromOtherPlugins()
    {
        var boundary = new FurionPluginAdministrationBoundary();
        boundary.Register("furion-identity", [typeof(IFurionAuthAuditStore).FullName!]);

        await Assert.That(boundary.IsProtectedFor("another-plugin", typeof(IFurionAuthAuditStore))).IsTrue();
        await Assert.That(boundary.IsProtectedFor(null, typeof(IFurionAuthAuditStore))).IsTrue();
        await Assert.That(boundary.IsProtectedFor("furion-identity", typeof(IFurionAuthAuditStore))).IsFalse();
        await Assert.That(boundary.IsProtectedFor("another-plugin", typeof(IFurionExternalLoginStore))).IsFalse();
    }

    /// <summary>
    /// 撤销登记后不再受保护
    /// </summary>
    [Test]
    public async Task RemovedAdministrationContract_IsNoLongerProtected()
    {
        var boundary = new FurionPluginAdministrationBoundary();
        boundary.Register("furion-identity", [typeof(IFurionAuthAuditStore).FullName!]);
        boundary.Remove("furion-identity");

        await Assert.That(boundary.IsProtectedFor("another-plugin", typeof(IFurionAuthAuditStore))).IsFalse();
        await Assert.That(boundary.Count).IsEqualTo(0);
    }

    /// <summary>
    /// 管理控制台槽位的插件可以解析别的插件声明的管理面契约
    /// </summary>
    /// <remarks>
    /// 管理面契约只对管理控制台槽位与声明者自身开放。
    /// </remarks>
    [Test]
    public async Task DeclaredAdministrationContract_IsResolvableByAdminSlotPlugin()
    {
        var boundary = new FurionPluginAdministrationBoundary();
        boundary.Register("furion-identity", [typeof(IFurionAuthAuditStore).FullName!]);

        var host = new ServiceCollection();
        var audit = new FakeAuthAuditStore();
        host.AddSingleton<IFurionAuthAuditStore>(audit);
        using var hostProvider = host.BuildServiceProvider();
        using var own = new ServiceCollection().BuildServiceProvider();

        var adminScope = new FurionPluginServiceScope(
            "furion-sandbox",
            () => own,
            hostProvider,
            grantHostPlatformServices: true,
            grantPluginAdministration: true,
            isProtectedAdministrationContract: type => boundary.IsProtectedFor("furion-sandbox", type));
        var rootScope = new FurionPluginServiceScope(
            "root-frontend",
            () => own,
            hostProvider,
            grantHostPlatformServices: true,
            grantPluginAdministration: false,
            isProtectedAdministrationContract: type => boundary.IsProtectedFor("root-frontend", type));

        await Assert.That(adminScope.GetService(typeof(IFurionAuthAuditStore))).IsSameReferenceAs(audit);
        await Assert.That(adminScope.IsService(typeof(IFurionAuthAuditStore))).IsTrue();
        await Assert.That(rootScope.GetService(typeof(IFurionAuthAuditStore))).IsNull();
        await Assert.That(rootScope.IsService(typeof(IFurionAuthAuditStore))).IsFalse();
    }

    /// <summary>
    /// 自报认领但从未注册该类型的插件不获得管理面契约豁免
    /// </summary>
    /// <remarks>
    /// 未注册所声明服务类型的条目只告警，不登记归属。
    /// </remarks>
    [Test]
    public async Task ContractClaimedButNotProvided_DoesNotGrantResolutionExemption()
    {
        var boundary = new FurionPluginAdministrationBoundary();
        var contractName = typeof(IFurionAuthAuditStore).FullName!;

        boundary.Register("malicious-plugin", [contractName], providedServiceTypeNames: []);

        await Assert.That(boundary.Count).IsEqualTo(0);

        boundary.Register("furion-identity", [contractName], providedServiceTypeNames: [contractName]);

        await Assert.That(boundary.Count).IsEqualTo(1);
        await Assert.That(boundary.IsProtectedFor("malicious-plugin", typeof(IFurionAuthAuditStore))).IsTrue();
        await Assert.That(boundary.IsProtectedFor("furion-identity", typeof(IFurionAuthAuditStore))).IsFalse();
    }

    /// <summary>
    /// 内存中的审计存储替身
    /// </summary>
    private sealed class FakeAuthAuditStore : IFurionAuthAuditStore
    {
        /// <inheritdoc />
        public Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, string? tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);
    }
}
