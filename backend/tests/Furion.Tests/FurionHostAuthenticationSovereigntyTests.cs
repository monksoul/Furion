// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 大脑认证方案与宿主默认方案的边界测试
/// </summary>
/// <remarks>
/// 大脑只注册方案与授权策略，不改写宿主选择的默认认证方案。
/// </remarks>
public sealed class FurionHostAuthenticationSovereigntyTests
{
    /// <summary>
    /// 验证大脑不改写宿主默认认证方案
    /// </summary>
    [Test]
    public async Task FurionDoesNotOverrideHostDefaultScheme()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme);
        builder.AddFurion();

        await using var app = builder.Build();
        var options = app.Services.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

        await Assert.That(options.DefaultScheme).IsEqualTo(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// 验证授权策略绑定 <c>FurionBearer</c> 方案
    /// </summary>
    [Test]
    public async Task FurionPolicy_ExplicitlyBindsFurionBearerScheme()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();

        await using var app = builder.Build();
        var policy = await app.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync(FurionDefaults.FurionPolicyName);

        await Assert.That(policy).IsNotNull();
        await Assert.That(policy!.AuthenticationSchemes).Contains(FurionDefaults.BearerAuthenticationScheme);
    }

    /// <summary>
    /// 验证插件认证方案注册后默认方案仍为空
    /// </summary>
    /// <remarks>
    /// 宿主必须显式选择默认方案。
    /// </remarks>
    [Test]
    public async Task ProviderScheme_IsRegistered_WithoutBecomingHostDefault()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();

        await using var app = builder.Build();
        var options = app.Services.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

        var schemeNames = options.Schemes.Select(static scheme => scheme.Name).ToList();
        await Assert.That(schemeNames).Contains(FurionDefaults.ProviderAuthenticationScheme);
        await Assert.That(schemeNames).Contains(FurionDefaults.BearerAuthenticationScheme);
        await Assert.That(options.DefaultScheme).IsNull();
        await Assert.That(options.DefaultAuthenticateScheme).IsNull();
        await Assert.That(options.DefaultChallengeScheme).IsNull();
    }
}
