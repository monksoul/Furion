// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 原生存储注册与消费关系的反射扫描
/// </summary>
/// <remarks>
/// 插件注册的每个身份服务都必须被本程序集的生产类型构造参数消费，或被原生 Identity 框架消费，
/// 不允许留下没人消费的平行契约注册。
/// 同时断言两个平行管理契约与其 EF 实现已从实现程序集和共享契约程序集中消失，
/// 且用户/角色管理控制器确实消费原生管理器与账号服务。
/// </remarks>
public sealed class NativeStoreWiringTests
{
    /// <summary>
    /// 原生 Identity 框架按构造函数或选项读取的服务，来源为 UserManager/RoleManager/SignInManager/PasswordHasher 的构造依赖与 IdentityOptions 配置读取
    /// </summary>
    private static readonly HashSet<Type> s_frameworkConsumed =
    [
        typeof(IUserStore<FurionIdentityUser>),
        typeof(IRoleStore<FurionIdentityRole>),
        typeof(IUserClaimsPrincipalFactory<FurionIdentityUser>),
        typeof(IUserConfirmation<FurionIdentityUser>),
        typeof(IPasswordHasher<FurionIdentityUser>),
        typeof(ILookupNormalizer),
        typeof(IUserValidator<FurionIdentityUser>),
        typeof(IPasswordValidator<FurionIdentityUser>),
        typeof(IRoleValidator<FurionIdentityRole>),
        typeof(IdentityErrorDescriber),
        typeof(IOptions<IdentityOptions>),
        typeof(UserManager<FurionIdentityUser>),
        typeof(RoleManager<FurionIdentityRole>),
        typeof(SignInManager<FurionIdentityUser>),
        typeof(ISecurityStampValidator),
        typeof(ITwoFactorSecurityStampValidator),
        typeof(IPasskeyHandler<FurionIdentityUser>),
    ];

    /// <summary>
    /// 共享契约扩展点，由本插件之外的管理槽或第三方登录插件解析，不能按生产构造参数判断
    /// </summary>
    private static readonly HashSet<Type> s_externalExtensionPoints =
    [
        typeof(IFurionExternalLoginStore),
    ];

    /// <summary>
    /// 插件注册的身份服务不得有未被消费的残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NoRegisteredIdentityService_IsUnconsumed(CancellationToken cancellationToken)
    {
        var services = BuildServices();
        var implementation = typeof(FurionIdentityModule).Assembly;

        await Assert.That(implementation.GetType("Furion.Identity.IFurionUserAdministrationStore", throwOnError: false)).IsNull();
        await Assert.That(implementation.GetType("Furion.Identity.FurionUserPage", throwOnError: false)).IsNull();
        await Assert.That(implementation.GetType("Furion.Identity.Data.EntityFrameworkUserAdministrationStore", throwOnError: false)).IsNull();
        await Assert.That(implementation.GetType("Furion.Identity.Data.EntityFrameworkRoleAdministrationStore", throwOnError: false)).IsNull();

        var contracts = typeof(IFurionUserDirectory).Assembly;
        await Assert.That(contracts.GetType("Furion.Identity.IFurionRoleAdministrationStore", throwOnError: false)).IsNull();
        await Assert.That(contracts.GetType("Furion.Identity.FurionRolePage", throwOnError: false)).IsNull();

        var roleParameters = typeof(RolesController).GetConstructors().Single().GetParameters().Select(static parameter => Unwrap(parameter.ParameterType)).ToArray();
        await Assert.That(roleParameters).Contains(typeof(RoleManager<FurionIdentityRole>));
        var userParameters = typeof(UsersController).GetConstructors().Single().GetParameters().Select(static parameter => Unwrap(parameter.ParameterType)).ToArray();
        await Assert.That(userParameters).Contains(typeof(FurionIdentityAccountService));

        var productionConstructors = implementation.GetTypes()
            .SelectMany(static type => type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            .SelectMany(static constructor => constructor.GetParameters())
            .Select(static parameter => Unwrap(parameter.ParameterType))
            .ToHashSet();
        var dead = services
            .Select(static descriptor => descriptor.ServiceType)
            .Where(static type => !IsInfrastructure(type))
            .Select(Unwrap)
            .Where(type => !productionConstructors.Contains(type)
                && !s_frameworkConsumed.Contains(type)
                && !s_externalExtensionPoints.Contains(type))
            .Distinct()
            .OrderBy(static type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        await Assert.That(dead).IsEmpty().Because("every registered identity service must be consumed by production code or the native Identity framework; dead: " + string.Join(", ", dead.Select(static type => type.FullName)));
    }

    /// <summary>
    /// 按插件注册面组装服务集合
    /// </summary>
    /// <remarks>
    /// 只登记插件自己的服务描述，不引入测试库上下文工厂，否则框架基础设施登记会干扰死注册扫描。
    /// </remarks>
    /// <returns>服务集合</returns>
    private static IServiceCollection BuildServices()
    {
        var services = new ServiceCollection();
        FurionIdentityModule.AddStores(services);
        return services;
    }

    /// <summary>
    /// 解包可枚举参数的元素类型
    /// </summary>
    /// <param name="type">参数类型</param>
    /// <returns>元素类型或原类型</returns>
    private static Type Unwrap(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? type.GetGenericArguments()[0]
            : type;

    /// <summary>
    /// 判断是否为选项、日志、容器自身等基础设施注册
    /// </summary>
    /// <param name="type">服务类型</param>
    /// <returns>基础设施返回真</returns>
    private static bool IsInfrastructure(Type type)
    {
        if (type == typeof(IServiceProvider) || type == typeof(IServiceScopeFactory) || type == typeof(ILoggerFactory))
        {
            return true;
        }

        var ns = type.Namespace ?? string.Empty;
        if (ns.StartsWith("Microsoft.Extensions.Options", StringComparison.Ordinal)
            || ns.StartsWith("Microsoft.Extensions.Diagnostics", StringComparison.Ordinal)
            || ns.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || ns.StartsWith("System.Diagnostics", StringComparison.Ordinal))
        {
            return true;
        }

        if (!type.IsGenericType)
        {
            return false;
        }

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(IOptions<>)
            || definition == typeof(IOptionsSnapshot<>)
            || definition == typeof(IOptionsMonitor<>)
            || definition == typeof(IOptionsMonitorCache<>)
            || definition == typeof(IOptionsFactory<>)
            || definition == typeof(IConfigureOptions<>)
            || definition == typeof(IConfigureNamedOptions<>)
            || definition == typeof(IPostConfigureOptions<>)
            || definition == typeof(IValidateOptions<>)
            || definition == typeof(ILogger<>)
            || definition == typeof(IEnumerable<>);
    }
}
