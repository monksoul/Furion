// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 自助更新本人资料测试
/// </summary>
/// <remarks>
/// 只改令牌对应的本人账号的显示名与邮箱。
/// 显示名为空或邮箱格式不对时拒绝，未认证返回 401。
/// </remarks>
public sealed class FurionIdentitySelfServiceProfileTests
{
    /// <summary>
    /// 验证资料更新写入显示名与邮箱
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateProfile_ValidRequest_UpdatesDisplayNameAndEmail(CancellationToken cancellationToken)
    {
        using var fixture = Fixture.Create();

        var result = await fixture.Controller.UpdateProfile(new UpdateProfileRequest(" 百小僧 ", " monk@example.com "), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(fixture.User.DisplayName).IsEqualTo("百小僧");
        await Assert.That(fixture.User.Email).IsEqualTo("monk@example.com");
    }

    /// <summary>
    /// 验证空邮箱清空邮箱
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateProfile_BlankEmail_ClearsEmail(CancellationToken cancellationToken)
    {
        using var fixture = Fixture.Create();

        var result = await fixture.Controller.UpdateProfile(new UpdateProfileRequest("百小僧", "   "), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(fixture.User.Email).IsNull();
    }

    /// <summary>
    /// 验证显示名为空时拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateProfile_BlankDisplayName_ThrowsValidation(CancellationToken cancellationToken)
    {
        using var fixture = Fixture.Create();

        var exception = (await Assert.That(async () => await fixture.Controller.UpdateProfile(new UpdateProfileRequest("  ", null), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.validation_failed");
        await Assert.That(fixture.User.DisplayName).IsEqualTo("旧名字");
    }

    /// <summary>
    /// 验证邮箱格式不对时拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateProfile_InvalidEmail_ThrowsValidation(CancellationToken cancellationToken)
    {
        using var fixture = Fixture.Create();

        var exception = (await Assert.That(async () => await fixture.Controller.UpdateProfile(new UpdateProfileRequest("百小僧", "not-an-email"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.validation_failed");
        await Assert.That(fixture.User.Email).IsEqualTo("old@example.com");
    }

    /// <summary>
    /// 验证令牌缺少用户标识时返回 401
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateProfile_NoIdentifier_ReturnsUnauthorized(CancellationToken cancellationToken)
    {
        using var fixture = Fixture.Create(identifier: null);

        var result = await fixture.Controller.UpdateProfile(new UpdateProfileRequest("百小僧", null), cancellationToken);

        await Assert.That(result).IsTypeOf<UnauthorizedResult>();
    }

    /// <summary>
    /// 测试夹具
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        /// <summary>
        /// 服务容器
        /// </summary>
        private readonly ServiceProvider _provider;

        /// <summary>
        /// 初始化夹具
        /// </summary>
        /// <param name="provider">服务容器</param>
        /// <param name="controller">被测控制器</param>
        /// <param name="user">当前用户</param>
        private Fixture(ServiceProvider provider, ProfileController controller, FurionIdentityUser user)
        {
            _provider = provider;
            Controller = controller;
            User = user;
        }

        /// <summary>
        /// 被测控制器
        /// </summary>
        public ProfileController Controller { get; }

        /// <summary>
        /// 当前用户
        /// </summary>
        public FurionIdentityUser User { get; }

        /// <summary>
        /// 组装夹具
        /// </summary>
        /// <param name="identifier">令牌里的用户标识，空表示未认证，默认 7</param>
        /// <returns>夹具</returns>
        public static Fixture Create(string? identifier = "7")
        {
            var services = new ServiceCollection();
            _ = services.AddLogging();
            _ = services.AddIdentityCore<FurionIdentityUser>();
            var store = new SingleUserStore();
            _ = services.AddSingleton<IUserStore<FurionIdentityUser>>(store);
            var provider = services.BuildServiceProvider();

            var user = new FurionIdentityUser { Id = 7, Username = "furion", DisplayName = "旧名字", Email = "old@example.com" };
            store.User = user;

            var principal = new ClaimsPrincipal(new ClaimsIdentity(
                identifier is null ? [] : [new Claim(ClaimTypes.NameIdentifier, identifier)],
                identifier is null ? null : "test"));
            var accessor = new FixedHttpContextAccessor(new DefaultHttpContext { User = principal });
            var db = new FurionIdentityDbContext(new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite("Data Source=:memory:").Options);
            var controller = new ProfileController(
                provider.GetRequiredService<UserManager<FurionIdentityUser>>(),
                new NoopRevoker(),
                accessor,
                db);

            return new Fixture(provider, controller, user);
        }

        /// <inheritdoc />
        public void Dispose() => _provider.Dispose();
    }

    /// <summary>
    /// 固定返回同一上下文的访问器
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private sealed class FixedHttpContextAccessor(HttpContext context) : IHttpContextAccessor
    {
        /// <inheritdoc />
        public HttpContext? HttpContext
        {
            get => context;
            set => throw new NotSupportedException();
        }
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

    /// <summary>
    /// 单用户内存存储
    /// </summary>
    private sealed class SingleUserStore : IUserStore<FurionIdentityUser>
    {
        /// <summary>
        /// 存储里的唯一用户
        /// </summary>
        public FurionIdentityUser? User { get; set; }

        /// <inheritdoc />
        public Task<IdentityResult> CreateAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IdentityResult> DeleteAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
            => Task.FromResult(User is not null && string.Equals(userId, User.Id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) ? User : null);

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => Task.FromResult(User);

        /// <inheritdoc />
        public Task<string?> GetNormalizedUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Username.ToUpperInvariant());

        /// <inheritdoc />
        public Task<string> GetUserIdAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id.ToString(CultureInfo.InvariantCulture));

        /// <inheritdoc />
        public Task<string?> GetUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Username);

        /// <inheritdoc />
        public Task SetNormalizedUserNameAsync(FurionIdentityUser user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task SetUserNameAsync(FurionIdentityUser user, string? userName, CancellationToken cancellationToken)
        {
            user.Username = userName ?? string.Empty;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<IdentityResult> UpdateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
        {
            User = user;
            return Task.FromResult(IdentityResult.Success);
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
