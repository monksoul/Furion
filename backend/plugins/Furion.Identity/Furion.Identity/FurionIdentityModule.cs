// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Modules;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scope;
using Furion.Tenancy;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Furion.Identity;

/// <summary>
/// 身份域模块
/// </summary>
/// <remarks>
/// 登记身份域服务。
/// </remarks>
internal sealed class FurionIdentityModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var environment = context.PluginEnvironment!;
        ConfigureIdentityServices(context.Services, environment.PluginId, environment.DataPath, environment.Configuration);
    }

    /// <summary>
    /// 登记身份域全部服务
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="configuration">插件配置节</param>
    internal static void ConfigureIdentityServices(IServiceCollection services, string pluginId, string dataPath, IConfiguration configuration)
    {
        var identityOptions = services.AddOptions<FurionIdentityOptions>().ValidateDataAnnotations();
        identityOptions.Bind(configuration);

        services.TryAddSingleton(static sp => new FurionIdentitySettings(sp.GetRequiredService<IOptions<FurionIdentityOptions>>().Value));

        services.AddDbContextFactory<FurionIdentityDbContext>((sp, options) =>
        {
            var identityOptions = sp.GetRequiredService<IOptions<FurionIdentityOptions>>().Value;
            new FurionIdentitySqliteDatabase(dataPath, pluginId).Configure(options, identityOptions.ConnectionString);
        }, ServiceLifetime.Singleton);

        services.TryAddSingleton(sp => new FurionIdentityInitialAdminNotice(
            dataPath,
            sp.GetService<ILogger<FurionIdentityInitialAdminNotice>>()));
        services.TryAddSingleton<IFurionStartupNoticeProvider, FurionIdentityStartupNoticeProvider>();
        services.TryAddScoped(sp => new FurionIdentityBootstrapper(
            sp.GetRequiredService<FurionIdentityDbContext>(),
            sp.GetRequiredService<FurionIdentitySettings>(),
            sp.GetRequiredService<ILogger<FurionIdentityBootstrapper>>(),
            sp.GetRequiredService<IPasswordHasher<FurionIdentityUser>>(),
            dataPath,
            sp.GetRequiredService<IHostEnvironment>(),
            sp.GetService<FurionIdentityInitialAdminNotice>(),
            sp.GetService<TimeProvider>()));
        services.TryAddSingleton<IPasswordHasher<FurionIdentityUser>, PasswordHasher<FurionIdentityUser>>();

        services.TryAddSingleton(sp =>
        {
            var furionIdentityOptions = sp.GetRequiredService<IOptions<FurionIdentityOptions>>().Value;
            var signingSecret = FurionIdentitySigningSecretStore.Resolve(
                pluginId,
                dataPath,
                furionIdentityOptions.TokenSigningSecret,
                sp.GetService<ILogger<FurionIdentityModule>>());
            return new FurionIdentityTokenService(
                signingSecret,
                sp.GetRequiredService<ILogger<FurionIdentityTokenService>>(),
                string.IsNullOrWhiteSpace(furionIdentityOptions.TokenIssuer) ? pluginId : furionIdentityOptions.TokenIssuer,
                furionIdentityOptions.TokenLifetimeHours,
                sp.GetService<TimeProvider>(),
                furionIdentityOptions.TokenAudience);
        });

        services.TryAddScoped<IFurionAuthenticationGate>(static sp =>
            new FurionIdentityAuthenticationGate(
                sp.GetRequiredService<FurionIdentityTokenService>(),
                sp.GetRequiredService<FurionIdentityDbContext>(),
                sp.GetRequiredService<IFurionTenant>()));
        services.TryAddSingleton<FurionIdentityPersistentLockoutBackoff>();
        services.TryAddScoped<IFurionAuthenticationScheme, FurionIdentityAuthenticationScheme>();
        services.TryAddSingleton<IFurionIdentityLoginThrottle, FurionIdentityLoginThrottle>();
        services.TryAddScoped<IFurionTokenRevoker>(static sp => new FurionIdentityTokenRevoker(
            sp.GetRequiredService<FurionIdentityDbContext>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<IFurionAuthAuditStore>(),
            sp.GetService<IHttpContextAccessor>()));
        services.TryAddSingleton(static sp => new FurionIdentityRetention(
            sp.GetRequiredService<FurionIdentitySettings>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<FurionIdentityRetention>>()));
        services.AddHostedService<FurionIdentityRetentionService>();
        services.TryAddScoped<IFurionAuthAuditStore, EntityFrameworkAuthAuditStore>();
        AddStores(services);
        services.TryAddScoped(sp => new FurionIdentitySetupService(
            sp.GetRequiredService<FurionIdentityDbContext>(),
            sp.GetRequiredService<FurionIdentityAccountService>(),
            sp.GetRequiredService<IFurionRoleStore>(),
            dataPath,
            sp.GetRequiredService<ILogger<FurionIdentitySetupService>>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<IFurionAuthAuditStore>(),
            sp.GetService<IHttpContextAccessor>()));
        services.TryAddScoped<IFurionTokenIssuer>(static sp => new FurionIdentityTokenIssuer(
            sp.GetRequiredService<FurionIdentityDbContext>(),
            sp.GetRequiredService<FurionIdentityTokenService>(),
            sp.GetRequiredService<FurionIdentitySettings>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<IFurionAuthAuditStore>(),
            sp.GetService<IHttpContextAccessor>(),
            sp.GetService<IFurionPluginIdentity>(),
            sp.GetService<ILogger<FurionIdentityTokenIssuer>>(),
            sp.GetService<IFurionTenantMembershipStore>(),
            grantAccessor: ResolveGrantAccessor(sp)));
        services.TryAddSingleton(static sp =>
            new FurionUserDirectory(
                sp.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<IFurionTenant>(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetService<IHttpContextAccessor>()));
        services.TryAddSingleton<IFurionUserDirectory>(static sp => sp.GetRequiredService<FurionUserDirectory>());
        services.TryAddSingleton<IFurionUserDirectoryAdministration>(static sp => sp.GetRequiredService<FurionUserDirectory>());
        services.TryAddSingleton<IFurionAccessAdministration>(sp => new FurionIdentityAccessAdministration(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IFurionPermissionCatalog>(),
            pluginId,
            sp.GetService<IFurionTenant>(),
            sp.GetService<IHttpContextAccessor>(),
            sp.GetService<ILogger<FurionIdentityAccessAdministration>>(),
            sp.GetService<TimeProvider>()));
    }

    /// <summary>
    /// 解析宿主请求级签发授权
    /// </summary>
    /// <remarks>
    /// 签发端对空授权按失败关闭处理。
    /// </remarks>
    /// <param name="services">插件受限视图</param>
    /// <returns>签发授权，没有请求作用域时为空</returns>
    private static IFurionAuthenticationGrantAccessor? ResolveGrantAccessor(IServiceProvider services)
    {
        try
        {
            return services.GetService<IFurionAuthenticationGrantAccessor>();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// 登记身份域存储契约的默认实现
    /// </summary>
    /// <remarks>
    /// 存储实现都是作用域服务，其他插件只按契约接口解析。
    /// 同时登记 ASP.NET Core Identity 的用户管理器与用户存储适配。
    /// </remarks>
    /// <param name="services">服务集合</param>
    internal static void AddStores(IServiceCollection services)
    {
        services.AddIdentityCore<FurionIdentityUser>().AddRoles<FurionIdentityRole>().AddSignInManager();
        services.AddOptions<IdentityOptions>().Configure<IOptions<FurionIdentityOptions>>(static (identity, plugin) =>
        {
            var options = plugin.Value;
            identity.Password.RequiredLength = options.PasswordRequiredLength;
            identity.Password.RequireDigit = options.PasswordRequireDigit;
            identity.Password.RequireLowercase = options.PasswordRequireLowercase;
            identity.Password.RequireUppercase = options.PasswordRequireUppercase;
            identity.Password.RequireNonAlphanumeric = options.PasswordRequireNonAlphanumeric;
            identity.Lockout.AllowedForNewUsers = true;
            identity.Lockout.MaxFailedAccessAttempts = options.LockoutMaxFailedAccessAttempts;
            identity.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(options.LockoutDurationMinutes);
        });
        services.AddOptions<PasswordHasherOptions>().Configure<IOptions<FurionIdentityOptions>>(static (hasher, plugin) => hasher.IterationCount = plugin.Value.PasswordHashIterations);
        services.TryAddScoped<IUserClaimsPrincipalFactory<FurionIdentityUser>, UserClaimsPrincipalFactory<FurionIdentityUser>>();
        services.Replace(ServiceDescriptor.Singleton<ILookupNormalizer, FurionIdentityLookupNormalizer>());
        services.TryAddScoped<IUserStore<FurionIdentityUser>, FurionIdentityUserStore>();
        services.TryAddScoped<IRoleStore<FurionIdentityRole>, FurionIdentityRoleStore>();
        services.TryAddScoped<FurionIdentityRoleReader>();
        services.TryAddScoped<FurionIdentityRolePermissionService>();
        services.TryAddScoped<FurionIdentityUserReader>();
        services.TryAddScoped<FurionIdentityAccountService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPasswordValidator<FurionIdentityUser>, FurionIdentityPasswordHardLimitValidator>());
        services.TryAddScoped<IFurionRoleStore, EntityFrameworkRoleStore>();
        services.TryAddScoped<IFurionExternalLoginStore, EntityFrameworkExternalLoginStore>();
        services.TryAddScoped<IFurionExternalLoginLookup, EntityFrameworkExternalLoginStore>();
        services.TryAddScoped<IFurionTenantMembershipStore, EntityFrameworkTenantMembershipStore>();
    }
}
