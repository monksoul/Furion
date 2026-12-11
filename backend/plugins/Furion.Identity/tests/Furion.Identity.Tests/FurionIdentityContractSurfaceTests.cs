// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel;
using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份共享契约的对外面测试
/// </summary>
/// <remarks>
/// 共享契约的公开接口不接收口令散列参数。
/// 用户与角色的管理写入口不在共享契约里。
/// </remarks>
public sealed class FurionIdentityContractSurfaceTests
{
    /// <summary>
    /// 验证共享契约不暴露管理存储与口令散列写入口
    /// </summary>
    [Test]
    public async Task SharedContracts_ExposeNoPasswordHashWriteSurface()
    {
        var contracts = typeof(FurionUserDirectoryRow).Assembly;

        await Assert.That(contracts.GetType("Furion.Identity.IFurionUserAdministrationStore", throwOnError: false)).IsNull();
        await Assert.That(contracts.GetType("Furion.Identity.IFurionRoleAdministrationStore", throwOnError: false)).IsNull();
        await Assert.That(contracts.GetType("Furion.Identity.FurionRolePage", throwOnError: false)).IsNull();

        foreach (var type in contracts.GetTypes().Where(static type => type.IsInterface && type.IsPublic))
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                foreach (var parameter in method.GetParameters())
                {
                    await Assert.That(parameter.Name).IsNotEqualTo("passwordHash").Because($"{type.FullName}.{method.Name} must not accept a password hash");
                }
            }
        }
    }

    /// <summary>
    /// 验证实现程序集不暴露平行管理契约及实现
    /// </summary>
    /// <remarks>
    /// 实现程序集的公开面不是契约，不承诺兼容。
    /// </remarks>
    [Test]
    public async Task ImplementationAssembly_ExposesNoParallelAdministrationContracts()
    {
        var implementation = typeof(FurionIdentityModule).Assembly;

        await Assert.That(implementation.GetType("Furion.Identity.IFurionUserAdministrationStore", throwOnError: false)).IsNull();
        await Assert.That(implementation.GetType("Furion.Identity.FurionUserPage", throwOnError: false)).IsNull();
        await Assert.That(implementation.GetType("Furion.Identity.Data.EntityFrameworkUserAdministrationStore", throwOnError: false)).IsNull();
        await Assert.That(implementation.GetType("Furion.Identity.Data.EntityFrameworkRoleAdministrationStore", throwOnError: false)).IsNull();
    }

    /// <summary>
    /// 验证实现程序集的内部服务对编辑器隐藏并标注为实现细节
    /// </summary>
    /// <remarks>
    /// 这些服务保持公开但必须标注编辑器隐藏。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ImplementationAssembly_HidesInternalServicesFromEditors(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var implementation = typeof(FurionIdentityModule).Assembly;
        foreach (var typeName in new[]
        {
            "Furion.Identity.Security.FurionIdentityAccountService",
            "Furion.Identity.Security.FurionIdentityUserReader",
            "Furion.Identity.Security.FurionIdentityRoleReader",
            "Furion.Identity.Security.FurionIdentityRolePermissionService",
            "Furion.Identity.Data.FurionIdentityDbContext",
            "Furion.Identity.Data.FurionIdentityDbContextFactory"
        })
        {
            var type = implementation.GetType(typeName, throwOnError: false);
            await Assert.That(type).IsNotNull();
            var browsable = type!.GetCustomAttribute<EditorBrowsableAttribute>();
            await Assert.That(browsable).IsNotNull();
            await Assert.That(browsable!.State).IsEqualTo(EditorBrowsableState.Never)
                .Because($"{typeName} is an implementation detail and must stay hidden from editors.");
        }
    }

    /// <summary>
    /// 验证未重写租户重载的第三方审计存储按失败关闭处理
    /// </summary>
    /// <remarks>
    /// 静默忽略租户过滤会把跨租户审计记录返回给调用方。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetRecentAsync_TenantOverload_NotOverridden_FailsClosed(CancellationToken cancellationToken)
    {
        IFurionAuthAuditStore store = new NonTenantAwareAuditStore();

        var exception = (await Assert.That(async () => await store.GetRecentAsync(10, "tenant-a", cancellationToken)).ThrowsExactly<NotSupportedException>())!;

        await Assert.That(exception.Message).Contains("tenant", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 只实现基础成员的第三方审计存储桩
    /// </summary>
    private sealed class NonTenantAwareAuditStore : IFurionAuthAuditStore
    {
        /// <inheritdoc />
        public Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);
    }
}
