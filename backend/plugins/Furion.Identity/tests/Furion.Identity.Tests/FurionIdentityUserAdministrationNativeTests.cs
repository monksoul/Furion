// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Globalization;
using System.Security.Claims;
using System.Text;

namespace Furion.Identity.Tests;

/// <summary>
/// 用户管理面走原生管理器的测试
/// </summary>
/// <remarks>
/// 创建用户必须经原生管理器校验器、口令哈希与用户存储，不能手工散列或直写 EF。
/// 口令硬性限制必须作为注册式口令校验器随原生管理器生效。
/// 容器沿用插件真实注册面，另加记录与拦截替身。
/// </remarks>
public sealed class FurionIdentityUserAdministrationNativeTests
{
    /// <summary>
    /// 验证建用户走原生校验器与口令哈希且只写一次存储
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateUser_UsesUserManagerValidatorsAndHasher(CancellationToken cancellationToken)
    {
        await using var fixture = await NativeFixture.CreateAsync(cancellationToken);

        var result = await fixture.Controller.Create(new CreateUserRequest("native-user", "Native", null, "Passw0rd!"), cancellationToken);

        var id = (int)((OkObjectResult)result).Value!;
        await using var verifyContext = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        var user = await verifyContext.Users.AsNoTracking().SingleAsync(candidate => candidate.Id == id, cancellationToken);
        var hasher = fixture.Scope.ServiceProvider.GetRequiredService<IPasswordHasher<FurionIdentityUser>>();
        await Assert.That(hasher.VerifyHashedPassword(user, user.PasswordHash, "Passw0rd!"))
            .IsNotEqualTo(PasswordVerificationResult.Failed)
            .Because("the stored hash must be produced by the registered IPasswordHasher");
        await Assert.That(fixture.Store.CreateCalls).IsEqualTo(1).Because("UserManager must persist through IUserStore.CreateAsync");
        await Assert.That(fixture.Store.UpdateCalls).IsEqualTo(0).Because("creating a user must not pre-insert and update it");
        await Assert.That(fixture.UserValidator.Calls).IsGreaterThan(0).Because("the registered IUserValidator must run inside UserManager");
    }

    /// <summary>
    /// 验证注册的口令硬性限制校验器被原生管理器消费
    /// </summary>
    /// <remarks>
    /// 超长口令在模型校验之外也必须被拒绝。
    /// 否则自助改密与种子路径会绕过硬性上限。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HardLimitValidator_IsRegisteredAndConsumedByUserManager(CancellationToken cancellationToken)
    {
        await using var fixture = await NativeFixture.CreateAsync(cancellationToken);
        var validators = fixture.Scope.ServiceProvider.GetServices<IPasswordValidator<FurionIdentityUser>>().ToArray();
        await Assert.That(validators.Any(static validator => validator is FurionIdentityPasswordHardLimitValidator)).IsTrue();

        var tooLong = new StringBuilder();
        for (var index = 0; index < 300; index++)
        {
            tooLong.Append((char)('a' + index % 26));
        }

        tooLong.Append("A1!");
        var manager = fixture.Scope.ServiceProvider.GetRequiredService<UserManager<FurionIdentityUser>>();
        var result = await manager.CreateAsync(new FurionIdentityUser { Username = "long-password-user", DisplayName = "Long" }, tooLong.ToString());

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Errors.Select(static error => error.Code)).Contains("PasswordHardLimit");
    }

    /// <summary>
    /// 验证管理员重置口令后旧口令失效并吊销令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResetPassword_UsesUserManagerAndRevokesTokens(CancellationToken cancellationToken)
    {
        await using var fixture = await NativeFixture.CreateAsync(cancellationToken);
        var id = await fixture.CreateUserAsync("reset-user", "Passw0rd!", cancellationToken);

        var result = await fixture.Controller.ResetPassword(id, new ResetPasswordRequest("Another1!Password"), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await using var verifyContext = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        var user = await verifyContext.Users.AsNoTracking().SingleAsync(candidate => candidate.Id == id, cancellationToken);
        var hasher = fixture.Scope.ServiceProvider.GetRequiredService<IPasswordHasher<FurionIdentityUser>>();
        await Assert.That(hasher.VerifyHashedPassword(user, user.PasswordHash, "Another1!Password")).IsNotEqualTo(PasswordVerificationResult.Failed);
        await Assert.That(hasher.VerifyHashedPassword(user, user.PasswordHash, "Passw0rd!")).IsEqualTo(PasswordVerificationResult.Failed);
        await Assert.That(fixture.Revoker.RevokedUserIds).Contains(id.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 验证重置口令遇策略拒绝时回滚且旧口令仍有效
    /// </summary>
    /// <remarks>
    /// 重置失败必须整体回滚。
    /// 留下空散列账号等于把口令登录变成空口令。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResetPassword_PolicyFailure_RollsBackAndKeepsOldPassword(CancellationToken cancellationToken)
    {
        await using var fixture = await NativeFixture.CreateAsync(cancellationToken);
        var id = await fixture.CreateUserAsync("rollback-user", "Passw0rd!", cancellationToken);
        fixture.BlockingValidator.BlockedPassword = "Blocked1!Password";

        var error = (await Assert.That(async () => await
            fixture.Controller.ResetPassword(id, new ResetPasswordRequest("Blocked1!Password"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(error.Code).IsEqualTo("user.password_policy");
        await using var verifyContext = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        var user = await verifyContext.Users.AsNoTracking().SingleAsync(candidate => candidate.Id == id, cancellationToken);
        var hasher = fixture.Scope.ServiceProvider.GetRequiredService<IPasswordHasher<FurionIdentityUser>>();
        await Assert.That(hasher.VerifyHashedPassword(user, user.PasswordHash, "Passw0rd!")).IsNotEqualTo(PasswordVerificationResult.Failed)
            .Because("a failed reset must not clear the existing password hash");
    }

    /// <summary>
    /// 验证删除用户清理角色、刷新令牌与外部绑定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteUser_CleansRoleTokenAndLoginRows(CancellationToken cancellationToken)
    {
        await using var fixture = await NativeFixture.CreateAsync(cancellationToken);
        var id = await fixture.CreateUserAsync("delete-user", "Passw0rd!", cancellationToken);
        _ = await fixture.CreateUserAsync("delete-keeper", "Passw0rd!", cancellationToken);
        await using (var seed = await fixture.Factory.CreateDbContextAsync(cancellationToken))
        {
            var role = new FurionIdentityRole { Name = "cleanup-role" };
            seed.Roles.Add(role);
            await seed.SaveChangesAsync(cancellationToken);
            seed.UserRoles.Add(new FurionIdentityUserRole { UserId = id, RoleId = role.Id, TenantId = string.Empty });
            seed.RefreshTokens.Add(new FurionIdentityRefreshToken
            {
                UserId = id,
                TokenHash = "hash-" + id,
                TenantId = string.Empty,
                ExpiresAt = DateTime.UtcNow.AddDays(1),
                AbsoluteExpiresAt = DateTime.UtcNow.AddDays(2)
            });
            seed.UserLogins.Add(new FurionIdentityUserLogin { UserId = id, ProviderId = "github", ExternalKey = "42", TenantId = string.Empty });
            await seed.SaveChangesAsync(cancellationToken);
        }

        var result = await fixture.Controller.Delete(id, cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(fixture.Store.DeleteCalls).IsEqualTo(1);
        await using var verifyContext = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        await Assert.That(await verifyContext.Users.AnyAsync(candidate => candidate.Id == id, cancellationToken)).IsFalse();
        await Assert.That(await verifyContext.UserRoles.AnyAsync(link => link.UserId == id, cancellationToken)).IsFalse();
        await Assert.That(await verifyContext.RefreshTokens.AnyAsync(token => token.UserId == id, cancellationToken)).IsFalse();
        await Assert.That(await verifyContext.UserLogins.AnyAsync(login => login.UserId == id, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 运行在真实注册面上的用户管理测试夹具
    /// </summary>
    private sealed class NativeFixture : IAsyncDisposable
    {
        /// <summary>
        /// 服务容器
        /// </summary>
        private readonly ServiceProvider _provider;

        /// <summary>
        /// 初始化夹具
        /// </summary>
        /// <param name="provider">服务容器</param>
        /// <param name="scope">作用域</param>
        /// <param name="controller">用户控制器</param>
        /// <param name="factory">上下文工厂</param>
        /// <param name="store">记录存储</param>
        /// <param name="userValidator">记录用户校验器</param>
        /// <param name="blockingValidator">拒绝指定口令的校验器</param>
        /// <param name="revoker">记录吊销器</param>
        private NativeFixture(
            ServiceProvider provider,
            IServiceScope scope,
            UsersController controller,
            IDbContextFactory<FurionIdentityDbContext> factory,
            RecordingUserStore store,
            CountingUserValidator userValidator,
            BlockingPasswordValidator blockingValidator,
            RecordingRevoker revoker)
        {
            _provider = provider;
            Scope = scope;
            Controller = controller;
            Factory = factory;
            Store = store;
            UserValidator = userValidator;
            BlockingValidator = blockingValidator;
            Revoker = revoker;
        }

        /// <summary>
        /// 作用域
        /// </summary>
        public IServiceScope Scope { get; }

        /// <summary>
        /// 用户控制器
        /// </summary>
        public UsersController Controller { get; }

        /// <summary>
        /// 上下文工厂
        /// </summary>
        public IDbContextFactory<FurionIdentityDbContext> Factory { get; }

        /// <summary>
        /// 记录写入次数的用户存储
        /// </summary>
        public RecordingUserStore Store { get; }

        /// <summary>
        /// 记录调用次数的用户校验器
        /// </summary>
        public CountingUserValidator UserValidator { get; }

        /// <summary>
        /// 拒绝指定口令的校验器
        /// </summary>
        public BlockingPasswordValidator BlockingValidator { get; }

        /// <summary>
        /// 记录吊销的用户标识
        /// </summary>
        public RecordingRevoker Revoker { get; }

        /// <summary>
        /// 组装真实注册面
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>夹具</returns>
        public static async Task<NativeFixture> CreateAsync(CancellationToken cancellationToken)
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync(cancellationToken);
            var services = new ServiceCollection();
            services.AddLogging();
            var accessor = new FixedContextAccessor();
            services.AddSingleton<IHttpContextAccessor>(accessor);
            accessor.HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(FurionIdentityAuthenticationGate.PermissionClaimType, FurionDefaults.WildcardPermission)],
                    "test"))
            };
            services.AddDbContextFactory<FurionIdentityDbContext>((_, options) => options.UseSqlite(connection));
            FurionIdentityModule.AddStores(services);
            services.AddSingleton<IFurionTenant, NullTenant>();
            var revoker = new RecordingRevoker();
            services.AddSingleton<IFurionTokenRevoker>(revoker);
            services.AddScoped(static provider => new FurionUserDirectory(
                provider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>(),
                TimeProvider.System,
                provider.GetRequiredService<IFurionTenant>(),
                provider.GetRequiredService<IServiceScopeFactory>()));
            services.AddScoped<IFurionUserDirectory>(static provider => provider.GetRequiredService<FurionUserDirectory>());
            services.AddScoped<IFurionUserDirectoryAdministration>(static provider => provider.GetRequiredService<FurionUserDirectory>());
            var userValidator = new CountingUserValidator();
            services.AddScoped<IUserValidator<FurionIdentityUser>>(_ => userValidator);
            var blockingValidator = new BlockingPasswordValidator();
            services.AddScoped<IPasswordValidator<FurionIdentityUser>>(_ => blockingValidator);
            services.RemoveAll<IUserStore<FurionIdentityUser>>();
            RecordingUserStore? store = null;
            services.AddScoped<IUserStore<FurionIdentityUser>>(provider =>
            {
                store = new RecordingUserStore(new FurionIdentityUserStore(provider.GetRequiredService<FurionIdentityDbContext>()));
                return store;
            });

            var provider = services.BuildServiceProvider();
            var scope = provider.CreateScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>();
            await using (var db = await factory.CreateDbContextAsync(cancellationToken))
            {
                await db.Database.MigrateAsync(cancellationToken);
            }

            var controller = ActivatorUtilities.CreateInstance<UsersController>(scope.ServiceProvider);
            _ = scope.ServiceProvider.GetRequiredService<IUserStore<FurionIdentityUser>>();
            return new NativeFixture(provider, scope, controller, factory, store!, userValidator, blockingValidator, revoker);
        }

        /// <summary>
        /// 经控制器创建用户并返回标识
        /// </summary>
        /// <param name="username">用户名</param>
        /// <param name="password">口令</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>用户标识</returns>
        public async Task<int> CreateUserAsync(string username, string password, CancellationToken cancellationToken)
        {
            var result = await Controller.Create(new CreateUserRequest(username, username, null, password), cancellationToken);
            return (int)((OkObjectResult)result).Value!;
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            Scope.Dispose();
            await _provider.DisposeAsync();
        }
    }

    /// <summary>
    /// 记录调用次数的用户名校验器
    /// </summary>
    private sealed class CountingUserValidator : IUserValidator<FurionIdentityUser>
    {
        /// <summary>
        /// 调用次数
        /// </summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public Task<IdentityResult> ValidateAsync(UserManager<FurionIdentityUser> manager, FurionIdentityUser user)
        {
            Calls++;
            return Task.FromResult(IdentityResult.Success);
        }
    }

    /// <summary>
    /// 拒绝指定口令的口令校验器
    /// </summary>
    private sealed class BlockingPasswordValidator : IPasswordValidator<FurionIdentityUser>
    {
        /// <summary>
        /// 被拒绝的口令，空表示不拒绝
        /// </summary>
        public string? BlockedPassword { get; set; }

        /// <inheritdoc />
        public Task<IdentityResult> ValidateAsync(UserManager<FurionIdentityUser> manager, FurionIdentityUser user, string? password) =>
            Task.FromResult(string.Equals(password, BlockedPassword, StringComparison.Ordinal)
                ? IdentityResult.Failed(new IdentityError { Code = "BlockedPassword", Description = "The test validator blocks this password." })
                : IdentityResult.Success);
    }

    /// <summary>
    /// 记录吊销调用的令牌吊销器
    /// </summary>
    private sealed class RecordingRevoker : IFurionTokenRevoker
    {
        /// <summary>
        /// 被吊销的用户标识
        /// </summary>
        public List<string> RevokedUserIds { get; } = [];

        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default)
        {
            lock (RevokedUserIds)
            {
                RevokedUserIds.Add(userId);
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
        {
            lock (RevokedUserIds)
            {
                RevokedUserIds.AddRange(userIds);
            }

            return Task.CompletedTask;
        }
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
    /// 固定返回同一上下文的访问器
    /// </summary>
    /// <remarks>
    /// 夹具在异步边界外也能读到同一上下文。
    /// </remarks>
    private sealed class FixedContextAccessor : IHttpContextAccessor
    {
        /// <inheritdoc />
        public HttpContext? HttpContext { get; set; }
    }
}
