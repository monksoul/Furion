// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Identity.Tests;

/// <summary>
/// 口令策略测试用的最小 Identity 容器
/// </summary>
/// <remarks>
/// 只装口令策略所需的服务，用户管理器与口令校验器。
/// 用户存储是桩实现，口令校验器不访问存储。
/// </remarks>
internal static class IdentityTestPasswordServices
{
    /// <summary>
    /// 进程内共享的容器，口令策略与存储无关
    /// </summary>
    private static readonly Lazy<ServiceProvider> s_provider = new(Create);

    /// <summary>
    /// 取用户管理器
    /// </summary>
    public static UserManager<FurionIdentityUser> UserManager => s_provider.Value.GetRequiredService<UserManager<FurionIdentityUser>>();

    /// <summary>
    /// 取口令校验器集合
    /// </summary>
    public static IEnumerable<IPasswordValidator<FurionIdentityUser>> PasswordValidators => s_provider.Value.GetServices<IPasswordValidator<FurionIdentityUser>>();

    /// <summary>
    /// 组装容器
    /// </summary>
    /// <returns>服务提供器</returns>
    private static ServiceProvider Create()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIdentityCore<FurionIdentityUser>();
        services.AddSingleton<IUserStore<FurionIdentityUser>, StubUserStore>();
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 只为构造用户管理器而存在的用户存储桩
    /// </summary>
    /// <remarks>
    /// 所有成员都按未实现处理，口令校验不触达存储。
    /// </remarks>
    private sealed class StubUserStore : IUserStore<FurionIdentityUser>
    {
        /// <inheritdoc />
        public Task<IdentityResult> CreateAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IdentityResult> DeleteAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => Task.FromResult<FurionIdentityUser?>(null);

        /// <inheritdoc />
        public Task<string?> GetNormalizedUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<string> GetUserIdAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<string?> GetUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Username);

        /// <inheritdoc />
        public Task SetNormalizedUserNameAsync(FurionIdentityUser user, string? normalizedName, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task SetUserNameAsync(FurionIdentityUser user, string? userName, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IdentityResult> UpdateAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
