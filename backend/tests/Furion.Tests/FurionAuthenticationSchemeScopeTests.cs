// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 认证方式登记的作用域解析测试
/// </summary>
/// <remarks>
/// 认证方式按请求作用域注册，登记登录请求体类型时在插件作用域内解析。
/// </remarks>
public sealed class FurionAuthenticationSchemeScopeTests
{
    /// <summary>
    /// 验证作用域认证方式的登录请求体类型被登记
    /// </summary>
    [Test]
    public async Task RegisterProviderLogin_ScopedScheme_RegistersLoginRequestType()
    {
        var services = new ServiceCollection();
        services.AddScoped<IFurionAuthenticationScheme, ScopeScheme>();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registry = new FurionProviderLoginRegistry();

        FurionAuthenticationEntry.RegisterProviderLogin(registry, "acme-auth", "Acme Auth", provider, NullLogger.Instance);

        var entry = (await Assert.That(registry.Snapshot()).HasSingleItem(static item => item.PluginId == "acme-auth"))!;
        await Assert.That(entry.DisplayName).IsEqualTo("Acme Auth");
        await Assert.That(entry.SupportsChallenge).IsFalse();
        await Assert.That(entry.LoginRequestType).IsEqualTo(typeof(ScopeScheme.LoginRequest));
    }

    /// <summary>
    /// 验证单例认证方式的登录请求体类型被登记
    /// </summary>
    [Test]
    public async Task RegisterProviderLogin_SingletonScheme_RegistersLoginRequestType()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IFurionAuthenticationScheme, ScopeScheme>();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registry = new FurionProviderLoginRegistry();

        FurionAuthenticationEntry.RegisterProviderLogin(registry, "acme-auth", "Acme Auth", provider, NullLogger.Instance);

        var entry = (await Assert.That(registry.Snapshot()).HasSingleItem(static item => item.PluginId == "acme-auth"))!;
        await Assert.That(entry.LoginRequestType).IsEqualTo(typeof(ScopeScheme.LoginRequest));
    }

    /// <summary>
    /// 验证未注册认证方式的插件不产生登记项
    /// </summary>
    [Test]
    public async Task RegisterProviderLogin_NoScheme_LeavesRegistryEmpty()
    {
        using var provider = new ServiceCollection().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registry = new FurionProviderLoginRegistry();

        FurionAuthenticationEntry.RegisterProviderLogin(registry, "acme-auth", "Acme Auth", provider, NullLogger.Instance);

        await Assert.That(registry.Snapshot()).IsEmpty();
    }

    /// <summary>
    /// 认证方式夹具
    /// </summary>
    private sealed class ScopeScheme : IFurionAuthenticationScheme
    {
        /// <summary>
        /// 登录请求体形状
        /// </summary>
        /// <param name="UserName">用户名</param>
        internal sealed record LoginRequest(string UserName);

        /// <inheritdoc />
        public bool SupportsChallenge => false;

        /// <inheritdoc />
        public string? TokenAuthorityPluginId => null;

        /// <inheritdoc />
        public Type? LoginRequestType => typeof(LoginRequest);

        /// <inheritdoc />
        public Task<FurionLoginResult?> AuthenticateAsync(FurionAuthenticationContext context, object? credentials, CancellationToken cancellationToken = default)
            => Task.FromResult<FurionLoginResult?>(null);

        /// <inheritdoc />
        public Task<Uri?> BuildChallengeUrlAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
            => Task.FromResult<Uri?>(null);

        /// <inheritdoc />
        public Task<FurionLoginResult?> HandleCallbackAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
            => Task.FromResult<FurionLoginResult?>(null);
    }
}
