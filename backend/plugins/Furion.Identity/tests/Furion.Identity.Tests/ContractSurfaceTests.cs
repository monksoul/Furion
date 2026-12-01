// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份共享契约的对外面测试
/// </summary>
/// <remarks>
/// 共享契约的公开接口不接收口令散列参数。
/// 用户与角色的管理写入口不在共享契约里。
/// </remarks>
public sealed class ContractSurfaceTests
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
}
