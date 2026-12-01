// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 令牌签发归属解析测试
/// </summary>
public sealed class FurionTokenAuthorityTests
{
    /// <summary>
    /// 验证未注册认证方式时签发给认证插件自己
    /// </summary>
    [Test]
    public async Task Resolve_NoScheme_FallsBackToProvider()
    {
        using var services = new ServiceCollection().BuildServiceProvider();

        await Assert.That(FurionTokenAuthority.Resolve(services, "github-auth")).IsEqualTo("github-auth");
    }

    /// <summary>
    /// 验证认证方式未声明时签发给认证插件自己
    /// </summary>
    [Test]
    public async Task Resolve_NoDeclaration_FallsBackToProvider()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IFurionAuthenticationScheme>(new StubScheme(null))
            .BuildServiceProvider();

        await Assert.That(FurionTokenAuthority.Resolve(services, "github-auth")).IsEqualTo("github-auth");
    }

    /// <summary>
    /// 验证声明的授权方案优先，空白声明回退到提供方
    /// </summary>
    /// <param name="declared">认证方案声明</param>
    /// <param name="expected">期望的授权方</param>
    [Test]
    [Arguments("furion-identity", "furion-identity")]
    [Arguments("  ", "github-auth")]
    public async Task Resolve_SchemeDeclaration_FallsBackToProvider(string declared, string expected)
    {
        using var services = new ServiceCollection()
            .AddSingleton<IFurionAuthenticationScheme>(new StubScheme(declared))
            .BuildServiceProvider();

        await Assert.That(FurionTokenAuthority.Resolve(services, "github-auth")).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证空服务提供程序抛参数异常
    /// </summary>
    [Test]
    public async Task Resolve_NullServices_Throws()
    {
        await Assert.That(() => FurionTokenAuthority.Resolve(null!, "github-auth")).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证空白插件标识抛参数异常
    /// </summary>
    [Test]
    public async Task Resolve_BlankProvider_Throws()
    {
        using var services = new ServiceCollection().BuildServiceProvider();

        await Assert.That(() => FurionTokenAuthority.Resolve(services, " ")).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 测试用认证方式
    /// </summary>
    /// <param name="authority">声明的签发插件标识</param>
    private sealed class StubScheme(string? authority) : IFurionAuthenticationScheme
    {
        /// <inheritdoc />
        public bool SupportsChallenge => false;

        /// <inheritdoc />
        public string? TokenAuthorityPluginId => authority;

        /// <inheritdoc />
        public Type? LoginRequestType => null;

        /// <inheritdoc />
        public Task<FurionLoginResult?> AuthenticateAsync(FurionAuthenticationContext context, object? credentials, CancellationToken cancellationToken = default) => Task.FromResult<FurionLoginResult?>(null);

        /// <inheritdoc />
        public Task<Uri?> BuildChallengeUrlAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default) => Task.FromResult<Uri?>(null);

        /// <inheritdoc />
        public Task<FurionLoginResult?> HandleCallbackAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default) => Task.FromResult<FurionLoginResult?>(null);
    }
}
