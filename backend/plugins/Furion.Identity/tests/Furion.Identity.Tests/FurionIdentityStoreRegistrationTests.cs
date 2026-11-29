// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域存储契约的默认实现注册测试
/// </summary>
/// <remarks>
/// 验证共享契约与内部管理服务在插件容器中按作用域注册并可解析为非空实例。
/// 数据库用内存 SQLite，用完即释放。
/// </remarks>
public sealed class FurionIdentityStoreRegistrationTests
{
    /// <summary>
    /// 验证存储契约与管理服务均为作用域注册
    /// </summary>
    [Test]
    public async Task Stores_AreRegisteredAsScoped()
    {
        var services = BuildServices();

        await Assert.That(services.DescriptorLifetime(typeof(IFurionRoleStore))).IsEqualTo(ServiceLifetime.Scoped);
        await Assert.That(services.DescriptorLifetime(typeof(IFurionExternalLoginStore))).IsEqualTo(ServiceLifetime.Scoped);
        await Assert.That(services.DescriptorLifetime(typeof(IFurionTenantMembershipStore))).IsEqualTo(ServiceLifetime.Scoped);
        await Assert.That(services.DescriptorLifetime(typeof(FurionIdentityUserReader))).IsEqualTo(ServiceLifetime.Scoped);
        await Assert.That(services.DescriptorLifetime(typeof(FurionIdentityAccountService))).IsEqualTo(ServiceLifetime.Scoped);
        await Assert.That(services.DescriptorLifetime(typeof(FurionIdentityRoleReader))).IsEqualTo(ServiceLifetime.Scoped);
        await Assert.That(services.DescriptorLifetime(typeof(FurionIdentityRolePermissionService))).IsEqualTo(ServiceLifetime.Scoped);
    }

    /// <summary>
    /// 验证存储契约与管理服务在作用域内均可解析为非空实例
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Stores_ResolveToNonNullInstances(CancellationToken cancellationToken)
    {
        var services = BuildServices();
        await using var provider = services.BuildServiceProvider();
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(cancellationToken);

        using var scope = provider.CreateScope();
        await Assert.That(scope.ServiceProvider.GetService<IFurionRoleStore>()).IsNotNull();
        await Assert.That(scope.ServiceProvider.GetService<IFurionExternalLoginStore>()).IsNotNull();
        await Assert.That(scope.ServiceProvider.GetService<IFurionTenantMembershipStore>()).IsNotNull();
        await Assert.That(scope.ServiceProvider.GetService<FurionIdentityUserReader>()).IsNotNull();
        await Assert.That(scope.ServiceProvider.GetService<FurionIdentityAccountService>()).IsNotNull();
        await Assert.That(scope.ServiceProvider.GetService<FurionIdentityRoleReader>()).IsNotNull();
        await Assert.That(scope.ServiceProvider.GetService<FurionIdentityRolePermissionService>()).IsNotNull();
    }

    /// <summary>
    /// 验证 UserManager 通过薄适配读取现有用户表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserManager_FindsUserThroughAdapter(CancellationToken cancellationToken)
    {
        var services = BuildServices();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>();
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
            db.Users.Add(new FurionIdentityUser
            {
                Username = "furion",
                DisplayName = "Admin",
                PasswordHash = "hash",
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<FurionIdentityUser>>();

        var found = await users.FindByNameAsync("furion");

        await Assert.That(found).IsNotNull();
        await Assert.That(found.Username).IsEqualTo("furion");
    }

    /// <summary>
    /// 验证 RoleManager 通过薄适配建角色并按名称查回
    /// </summary>
    /// <remarks>
    /// 角色管理走原生 RoleManager 与 IRoleStore，角色管理端点也由它写入。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleManager_CreatesAndFindsRoleThroughAdapter(CancellationToken cancellationToken)
    {
        var services = BuildServices();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>();
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FurionIdentityRole>>();
        var created = await roles.CreateAsync(new FurionIdentityRole { Name = "Admin" });
        var found = await roles.FindByNameAsync("admin");

        await Assert.That(created.Succeeded).IsTrue();
        await Assert.That(found).IsNotNull();
        await Assert.That(found!.Name).IsEqualTo("Admin");
    }

    /// <summary>
    /// 验证 UserManager 经原生用户角色存储增删角色
    /// </summary>
    /// <remarks>
    /// 用户角色关联仍落在现有 UserRoles 表，读写都走 Identity 契约。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UserManager_AddsAndRemovesRoleThroughAdapter(CancellationToken cancellationToken)
    {
        var services = BuildServices();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>();
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<FurionIdentityUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FurionIdentityRole>>();
        var user = new FurionIdentityUser { Username = "role-user", DisplayName = "Role User" };
        await users.CreateAsync(user);
        await roles.CreateAsync(new FurionIdentityRole { Name = "Ops" });

        await users.AddToRoleAsync(user, "Ops");
        var names = await users.GetRolesAsync(user);
        var inRole = await users.IsInRoleAsync(user, "Ops");
        await users.RemoveFromRoleAsync(user, "Ops");
        var after = await users.GetRolesAsync(user);

        await Assert.That(names).Contains("Ops");
        await Assert.That(inRole).IsTrue();
        await Assert.That(after).IsEmpty();
    }

    /// <summary>
    /// 验证管理面角色存储能读到经 UserManager 写入的角色分配
    /// </summary>
    /// <remarks>
    /// 角色分配只有一张 UserRoles 表，Identity 写入的行必须对租户感知的管理面可见。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoleStore_SeesRolesAssignedThroughUserManager(CancellationToken cancellationToken)
    {
        var services = BuildServices();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>();
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<FurionIdentityUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FurionIdentityRole>>();
        var roleStore = scope.ServiceProvider.GetRequiredService<IFurionRoleStore>();
        var user = new FurionIdentityUser { Username = "parity-user", DisplayName = "Parity User", TenantId = "t1" };
        await users.CreateAsync(user);
        await roles.CreateAsync(new FurionIdentityRole { Name = "Auditor" });
        await users.AddToRoleAsync(user, "Auditor");

        var names = await roleStore.GetRolesAsync(user.Id, "t1", cancellationToken);

        await Assert.That(names).Contains("Auditor");
    }

    /// <summary>
    /// 按插件模块的口径组装最小容器
    /// </summary>
    /// <returns>服务集合</returns>
    private static IServiceCollection BuildServices()
    {
        var services = new ServiceCollection();
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        services.AddDbContextFactory<FurionIdentityDbContext>((_, options) => options.UseSqlite(connection));
        FurionIdentityModule.AddStores(services);
        services.AddSingleton<IFurionTokenRevoker, NoopRevoker>();
        return services;
    }

    /// <summary>
    /// 不执行吊销的令牌吊销器
    /// </summary>
    private sealed class NoopRevoker : IFurionTokenRevoker
    {
        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

/// <summary>
/// 服务集合的生命周期取数扩展
/// </summary>
internal static class ServiceCollectionExtensions
{
    /// <summary>
    /// 取指定服务类型首个注册的生命周期
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>注册生命周期</returns>
    public static ServiceLifetime DescriptorLifetime(this IServiceCollection services, Type serviceType)
        => services.First(descriptor => descriptor.ServiceType == serviceType).Lifetime;
}
