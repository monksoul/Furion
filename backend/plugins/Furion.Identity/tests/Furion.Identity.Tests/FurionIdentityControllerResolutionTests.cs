// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份控制器从插件容器解析的测试
/// </summary>
/// <remarks>
/// 控制器构造参数必须全部由插件容器提供，不能依赖测试手工 new。
/// </remarks>
public sealed class FurionIdentityControllerResolutionTests
{
    /// <summary>
    /// 用户控制器可由真实注册面解析
    /// </summary>
    [Test]
    public async Task UsersController_ResolvesFromPluginServiceProvider()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddDbContextFactory<FurionIdentityDbContext>((_, options) => options.UseSqlite(connection));
        FurionIdentityModule.AddStores(services);
        services.AddSingleton<IFurionTenant, NullTenant>();
        services.AddSingleton<IFurionTokenRevoker, NoopRevoker>();
        services.AddScoped<FurionUserDirectory>(static provider => new FurionUserDirectory(
            provider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>(),
            TimeProvider.System,
            provider.GetRequiredService<IFurionTenant>(),
            provider.GetRequiredService<IServiceScopeFactory>()));
        services.AddScoped<IFurionUserDirectory>(static provider => provider.GetRequiredService<FurionUserDirectory>());
        services.AddScoped<IFurionUserDirectoryAdministration>(static provider => provider.GetRequiredService<FurionUserDirectory>());

        using var providerRoot = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = false });
        using var scope = providerRoot.CreateScope();
        var controller = ActivatorUtilities.CreateInstance<UsersController>(scope.ServiceProvider);

        await Assert.That(controller).IsNotNull();
    }

    /// <summary>
    /// 验证控制器权限短码与冻结值一致
    /// </summary>
    [Test]
    public async Task Permissions_UseConstants()
    {
        var expected = new HashSet<string>(StringComparer.Ordinal)
        {
            "audits.view",
            "roles.view",
            "roles.manage",
            "users.view",
            "users.manage"
        };
        var actual = new HashSet<string>(StringComparer.Ordinal);
        foreach (var controller in new[] { typeof(AuditsController), typeof(RolesController), typeof(UsersController) })
        {
            foreach (var attribute in controller.GetCustomAttributes<FurionPermissionAttribute>(inherit: true)
                         .Concat(controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                             .SelectMany(static method => method.GetCustomAttributes<FurionPermissionAttribute>(inherit: true))))
            {
                actual.Add(attribute.Permission);
            }
        }

        await Assert.That(actual.SetEquals(expected)).IsTrue();
    }

    /// <summary>
    /// 自助改密绑定 Furion 授权策略，不跟随宿主默认方案
    /// </summary>
    [Test]
    public async Task ProfileController_BindsFurionPolicy()
    {
        var attribute = typeof(ProfileController).GetCustomAttribute<AuthorizeAttribute>();

        await Assert.That(attribute).IsNotNull();
        await Assert.That(attribute.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
    }

    /// <summary>
    /// 无租户上下文
    /// </summary>
    private sealed class NullTenant : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => null;

        /// <inheritdoc />
        public string? TenantId => null;

        /// <inheritdoc />
        public string? KeyPrefix => null;

        /// <inheritdoc />
        public string QualifyKey(string key) => key;

        /// <inheritdoc />
        public string QualifyPath(string path) => path;
    }

    /// <summary>
    /// 不执行吊销的替身
    /// </summary>
    private sealed class NoopRevoker : IFurionTokenRevoker
    {
        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
