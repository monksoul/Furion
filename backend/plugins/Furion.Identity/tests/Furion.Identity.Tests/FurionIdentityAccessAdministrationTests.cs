// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域访问管理面契约的测试
/// </summary>
/// <remarks>
/// 用户与角色的读写走身份域自己的服务。
/// 实体不存在时返回空或假，空白标识按参数错误处理。
/// 业务异常带身份插件标识，错误码不随调用方变化。
/// </remarks>
[NotInParallel]
public sealed class FurionIdentityAccessAdministrationTests
{
    /// <summary>
    /// 验证用户与角色的完整读写
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UsersAndRoles_RoundTrip(CancellationToken cancellationToken)
    {
        var directory = CreateDirectory();
        try
        {
            var administration = CreateAdministration(directory);
            var userId = await administration.CreateUserAsync(new FurionUserCreateRequest("alice", "Alice", "alice@example.com", "Passw0rd!2026"), cancellationToken);
            _ = await administration.CreateUserAsync(new FurionUserCreateRequest("bob", "Bob", null, "Passw0rd!2026"), cancellationToken);
            var roleId = await administration.CreateRoleAsync(new FurionRoleCreateRequest("operators", "Operators"), cancellationToken);

            var users = await administration.ListUsersAsync(cancellationToken);
            await Assert.That(users.Count).IsEqualTo(2);
            var user = users.First(row => string.Equals(row.Id, userId, StringComparison.Ordinal));
            await Assert.That(user.Username).IsEqualTo("alice");
            await Assert.That(user.IsEnabled).IsTrue();

            var found = await administration.FindUserAsync(userId, cancellationToken);
            await Assert.That(found).IsNotNull();

            await Assert.That(await administration.UpdateUserAsync(userId, new FurionUserUpdateRequest("Alice A", null, false), cancellationToken)).IsTrue();
            await Assert.That((await administration.FindUserAsync(userId, cancellationToken))!.IsEnabled).IsFalse();

            await Assert.That(await administration.ResetUserPasswordAsync(userId, "Passw0rd!2027", cancellationToken)).IsTrue();

            await Assert.That(await administration.SetRolePermissionsAsync(roleId, ["acme.sample.view"], cancellationToken)).IsTrue();
            var granted = await administration.GetRolePermissionsAsync(roleId, cancellationToken);
            await Assert.That(granted).IsEquivalentTo(["acme.sample.view"], CollectionOrdering.Matching);

            await Assert.That(await administration.SetUserRolesAsync(userId, [roleId], cancellationToken)).IsTrue();
            var assigned = await administration.GetUserRolesAsync(userId, cancellationToken);
            await Assert.That(assigned).IsEquivalentTo([roleId], CollectionOrdering.Matching);

            var roles = await administration.ListRolesAsync(cancellationToken);
            var role = (await Assert.That(roles).HasSingleItem())!;
            await Assert.That(role.Name).IsEqualTo("operators");
            await Assert.That(role.PermissionCount).IsEqualTo(1);

            await Assert.That(await administration.DeleteUserAsync(userId, cancellationToken)).IsTrue();
            await Assert.That(await administration.DeleteRoleAsync(roleId, cancellationToken)).IsTrue();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证实体不存在时返回空或假
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UnknownEntity_ReturnsEmptyOrFalse(CancellationToken cancellationToken)
    {
        var directory = CreateDirectory();
        try
        {
            var administration = CreateAdministration(directory);

            await Assert.That(await administration.FindUserAsync("999", cancellationToken)).IsNull();
            await Assert.That(await administration.FindUserAsync("not-a-number", cancellationToken)).IsNull();
            await Assert.That(await administration.UpdateUserAsync("999", new FurionUserUpdateRequest("Nobody", null, true), cancellationToken)).IsFalse();
            await Assert.That(await administration.DeleteUserAsync("999", cancellationToken)).IsFalse();
            await Assert.That(await administration.ResetUserPasswordAsync("999", "Passw0rd!2026", cancellationToken)).IsFalse();
            await Assert.That(await administration.GetUserRolesAsync("999", cancellationToken)).IsNull();
            await Assert.That(await administration.SetUserRolesAsync("999", [], cancellationToken)).IsFalse();
            await Assert.That(await administration.GetRolePermissionsAsync("999", cancellationToken)).IsNull();
            await Assert.That(await administration.SetRolePermissionsAsync("999", [], cancellationToken)).IsFalse();
            await Assert.That(await administration.UpdateRoleAsync("999", new FurionRoleUpdateRequest("nobody", null), cancellationToken)).IsFalse();
            await Assert.That(await administration.DeleteRoleAsync("999", cancellationToken)).IsFalse();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证空白标识按参数错误处理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BlankIdentifier_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var directory = CreateDirectory();
        try
        {
            var administration = CreateAdministration(directory);

            await Assert.That(async () => await administration.FindUserAsync("  ", cancellationToken)).ThrowsExactly<ArgumentException>();
            await Assert.That(async () => await administration.DeleteRoleAsync(string.Empty, cancellationToken)).ThrowsExactly<ArgumentException>();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证业务异常带身份插件标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BusinessFailure_CarriesProviderPluginId(CancellationToken cancellationToken)
    {
        var directory = CreateDirectory();
        try
        {
            var administration = CreateAdministration(directory);

            var error = (await Assert.That(async () => await administration.CreateUserAsync(new FurionUserCreateRequest("bob", "Bob", null, "short"), cancellationToken))
                .ThrowsExactly<FurionIdentityException>())!;
            await Assert.That(error.Code).IsEqualTo("user.password_policy");
            await Assert.That(error.SourcePluginId).IsEqualTo("furion-identity");
            await Assert.That(administration.ProviderPluginId).IsEqualTo("furion-identity");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证最后一个启用管理员受保护
    /// </summary>
    /// <remarks>
    /// 唯一的启用管理员不能删除也不能停用，内置管理员角色标记为受保护。
    /// 有第二个启用管理员后保护解除。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LastAdministrator_IsProtectedFromDeleteAndDisable(CancellationToken cancellationToken)
    {
        var directory = CreateDirectory();
        try
        {
            var (provider, administration) = CreateHost(directory, SeedAdministratorRole);
            var aliceId = await administration.CreateUserAsync(new FurionUserCreateRequest("alice", "Alice", null, "Passw0rd!2026"), cancellationToken);
            var bobId = await administration.CreateUserAsync(new FurionUserCreateRequest("bob", "Bob", null, "Passw0rd!2026"), cancellationToken);
            AssignAdministrator(provider, aliceId);

            var users = await administration.ListUsersAsync(cancellationToken);
            await Assert.That(users.First(row => string.Equals(row.Id, aliceId, StringComparison.Ordinal)).IsProtected).IsTrue();
            await Assert.That(users.First(row => string.Equals(row.Id, bobId, StringComparison.Ordinal)).IsProtected).IsFalse();
            await Assert.That((await administration.FindUserAsync(aliceId, cancellationToken))!.IsProtected).IsTrue();

            var roles = await administration.ListRolesAsync(cancellationToken);
            await Assert.That(roles.First(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName).IsProtected).IsTrue();

            var deleteError = (await Assert.That(async () => await administration.DeleteUserAsync(aliceId, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
            await Assert.That(deleteError.Code).IsEqualTo("user.last_admin_guard");

            var disableError = (await Assert.That(async () => await administration.UpdateUserAsync(aliceId, new FurionUserUpdateRequest("Alice", null, false), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
            await Assert.That(disableError.Code).IsEqualTo("user.last_admin_guard");

            AssignAdministrator(provider, bobId);
            await Assert.That((await administration.ListUsersAsync(cancellationToken)).All(static row => !row.IsProtected)).IsTrue();
            await Assert.That(await administration.DeleteUserAsync(aliceId, cancellationToken)).IsTrue();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 创建临时数据目录
    /// </summary>
    /// <returns>目录路径</returns>
    private static string CreateDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-access-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// 删除临时数据目录
    /// </summary>
    /// <param name="directory">目录路径</param>
    private static void DeleteDirectory(string directory)
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }

    /// <summary>
    /// 按插件注册面装配访问管理面
    /// </summary>
    /// <param name="dataPath">数据目录</param>
    /// <returns>访问管理面</returns>
    private static IFurionAccessAdministration CreateAdministration(string dataPath) => CreateHost(dataPath).Administration;

    /// <summary>
    /// 按插件注册面装配服务容器与访问管理面
    /// </summary>
    /// <param name="dataPath">数据目录</param>
    /// <param name="seed">迁移后的播种回调，默认空</param>
    /// <returns>服务容器与访问管理面</returns>
    private static (ServiceProvider Provider, IFurionAccessAdministration Administration) CreateHost(string dataPath, Action<FurionIdentityDbContext>? seed = null)
    {
        var services = new ServiceCollection();
        _ = services.AddLogging(static logging => logging.SetMinimumLevel(LogLevel.Warning));
        _ = services.AddSingleton(CreateAccessor());
        _ = services.AddSingleton<IFurionPermissionCatalog>(new StubCatalog());
        FurionIdentityModule.ConfigureIdentityServices(services, "furion-identity", dataPath, new ConfigurationBuilder().Build());
        var provider = services.BuildServiceProvider();
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FurionIdentityDbContext>();
            db.Database.Migrate();
            seed?.Invoke(db);
        }

        return (provider, provider.GetRequiredService<IFurionAccessAdministration>());
    }

    /// <summary>
    /// 播种内置管理员角色
    /// </summary>
    /// <param name="db">身份域数据库上下文</param>
    private static void SeedAdministratorRole(FurionIdentityDbContext db)
    {
        _ = db.Roles.Add(new FurionIdentityRole { Name = FurionIdentityBootstrapper.BuiltInAdminRoleName, CreatedAt = DateTime.UtcNow });
        _ = db.SaveChanges();
    }

    /// <summary>
    /// 把用户加进内置管理员角色
    /// </summary>
    /// <param name="provider">服务容器</param>
    /// <param name="userId">用户标识</param>
    private static void AssignAdministrator(ServiceProvider provider, string userId)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FurionIdentityDbContext>();
        var role = db.Roles.First(candidate => candidate.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName);
        _ = db.UserRoles.Add(new FurionIdentityUserRole
        {
            UserId = int.Parse(userId, CultureInfo.InvariantCulture),
            RoleId = role.Id,
            TenantId = string.Empty
        });
        _ = db.SaveChanges();
    }

    /// <summary>
    /// 创建带通配权限调用者的请求上下文访问器
    /// </summary>
    /// <returns>请求上下文访问器</returns>
    private static IHttpContextAccessor CreateAccessor()
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "9999"), new Claim(ClaimTypes.Name, "root"), new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, FurionDefaults.WildcardPermission)],
            "Test");
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        return new StubHttpContextAccessor(context);
    }

    /// <summary>
    /// 测试用请求上下文访问器
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private sealed class StubHttpContextAccessor(HttpContext context) : IHttpContextAccessor
    {
        /// <inheritdoc />
        public HttpContext? HttpContext { get; set; } = context;
    }

    /// <summary>
    /// 测试用权限目录
    /// </summary>
    private sealed class StubCatalog : IFurionPermissionCatalog
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionPermissionDefinition> List() =>
            new[] { new FurionPermissionDefinition("acme.sample.view", "acme", "sample.view", "Sample View", null) };
    }
}
