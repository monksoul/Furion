// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份共享契约的对外面测试
/// </summary>
/// <remarks>
/// 口令散列只留在身份插件内部，共享契约不提供任何口令散列写入面。
/// 用户与角色的管理写入口已收敛到原生 UserManager/RoleManager，不再有平行管理契约。
/// </remarks>
public sealed class ContractSurfaceTests
{
    /// <summary>
    /// 共享契约不包含用户管理存储，别的插件拿不到口令散列写入口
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
    /// 实现程序集不再暴露平行管理契约与其 EF 实现
    /// </summary>
    /// <remarks>
    /// 管理写入口是原生 UserManager/RoleManager，平行契约与其默认实现一并移除。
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
}
