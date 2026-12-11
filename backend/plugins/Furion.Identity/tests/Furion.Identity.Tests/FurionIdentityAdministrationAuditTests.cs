// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Furion.Plugins.Registry;
using Furion.Plugins.Scanning;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 管理写操作审计的测试
/// </summary>
/// <remarks>
/// 管理控制器写操作记录操作者、动作与目标。
/// </remarks>
public sealed class FurionIdentityAdministrationAuditTests
{
    /// <summary>
    /// 验证用户与角色管理写操作记录操作者、动作与目标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AdminMutations_RecordActorAndAction(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-admin-audit-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        try
        {
            var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
                .UseSqlite($"Data Source={databasePath}")
                .Options;
            int userId;
            int roleId;
            await using (var db = new FurionIdentityDbContext(options))
            {
                db.Database.Migrate();
                var accessor = CreateAccessor();
                var auditStore = new EntityFrameworkAuthAuditStore(db);
                var tenant = new HostTenant();
                var userDirectory = new FurionUserDirectory(new TestDbContextFactory(options));
                var users = new UsersController(
                    new FurionIdentityAccountService(CreateUserManager(db), db, new NoopTokenRevoker()),
                    new FurionIdentityUserReader(db),
                    accessor,
                    userDirectory,
                    userDirectory,
                    new EntityFrameworkRoleStore(db),
                    tenant,
                    auditStore,
                    TimeProvider.System);
                var roles = new RolesController(
                    new RoleManager<FurionIdentityRole>(
                        new FurionIdentityRoleStore(db),
                        [new RoleValidator<FurionIdentityRole>(new IdentityErrorDescriber())],
                        new FurionIdentityLookupNormalizer(),
                        new IdentityErrorDescriber(),
                        NullLogger<RoleManager<FurionIdentityRole>>.Instance),
                    new FurionIdentityRolePermissionService(db),
                    new FurionIdentityRoleReader(db),
                    new EmptyScanner(),
                    new NoopTokenRevoker(),
                    tenant,
                    accessor,
                    db,
                    auditStore,
                    TimeProvider.System);

                var created = (await Assert.That(await users.Create(new CreateUserRequest("audited-user", "Audited User", null, "Passw0rd!2026"), cancellationToken)).IsTypeOf<OkObjectResult>())!;
                userId = (int)created.Value!;
                var roleCreated = (await Assert.That(await roles.Create(new CreateRoleRequest("audited-role", null), cancellationToken)).IsTypeOf<OkObjectResult>())!;
                roleId = (int)roleCreated.Value!;

                var entries = await auditStore.GetRecentAsync(10, cancellationToken);
                var userEntry = entries.First(entry => entry.Action == "user.create");
                await Assert.That(userEntry.ActorUserId).IsEqualTo(7);
                await Assert.That(userEntry.Username).IsEqualTo("alice");
                await Assert.That(userEntry.TargetType).IsEqualTo("user");
                await Assert.That(userEntry.TargetId).IsEqualTo(userId.ToString(CultureInfo.InvariantCulture));
                var roleEntry = entries.First(entry => entry.Action == "role.create");
                await Assert.That(roleEntry.ActorUserId).IsEqualTo(7);
                await Assert.That(roleEntry.TargetType).IsEqualTo("role");
                await Assert.That(roleEntry.TargetId).IsEqualTo(roleId.ToString(CultureInfo.InvariantCulture));
            }
        }
        finally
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
    }

    /// <summary>
    /// 创建带操作者声明的请求上下文访问器
    /// </summary>
    /// <returns>HTTP 上下文访问器</returns>
    private static IHttpContextAccessor CreateAccessor()
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Name, "alice")],
                "test"))
        };
        return new HttpContextAccessor { HttpContext = context };
    }

    /// <summary>
    /// 创建用户管理器
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <returns>用户管理器</returns>
    private static UserManager<FurionIdentityUser> CreateUserManager(FurionIdentityDbContext db) =>
        new(
            new FurionIdentityUserStore(db),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<FurionIdentityUser>(),
            [new UserValidator<FurionIdentityUser>(new IdentityErrorDescriber())],
            [new PasswordValidator<FurionIdentityUser>(new IdentityErrorDescriber()), new FurionIdentityPasswordHardLimitValidator()],
            new FurionIdentityLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<FurionIdentityUser>>.Instance);

    /// <summary>
    /// 宿主域租户
    /// </summary>
    private sealed class HostTenant : IFurionTenant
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
    /// 空插件扫描器
    /// </summary>
    private sealed class EmptyScanner : IFurionPluginTypeScanner
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginSnapshot> GetActivePluginAssemblies() => [];

        /// <inheritdoc />
        public IReadOnlyList<string> ScanTypes(FurionPluginTypeScanRequest request) => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginAttributedType> ScanAttributedTypes(FurionPluginAttributeScanRequest request) => [];
    }

    /// <summary>
    /// 不执行吊销的令牌吊销器
    /// </summary>
    private sealed class NoopTokenRevoker : IFurionTokenRevoker
    {
        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
