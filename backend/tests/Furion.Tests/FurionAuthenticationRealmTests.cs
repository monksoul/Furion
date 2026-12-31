// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using System.Buffers.Text;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 身份域解析与端点接受域测试
/// </summary>
public sealed class FurionAuthenticationRealmTests
{
    /// <summary>
    /// 验证从令牌载荷读取签发方
    /// </summary>
    [Test]
    public async Task ReadIssuer_ReturnsIssuerOfJwtShapedToken()
    {
        var token = BuildToken(new { iss = "furion-marketplace", sub = "1" });

        await Assert.That(FurionAuthenticationRealms.ReadIssuer(token)).IsEqualTo("furion-marketplace");
    }

    /// <summary>
    /// 验证非 JWT 与缺少签发方的令牌返回空
    /// </summary>
    [Test]
    public async Task ReadIssuer_NonJwtOrMissingIssuer_ReturnsNull()
    {
        await Assert.That(FurionAuthenticationRealms.ReadIssuer("opaque-token")).IsNull();
        await Assert.That(FurionAuthenticationRealms.ReadIssuer(BuildToken(new { sub = "1" }))).IsNull();
    }

    /// <summary>
    /// 验证写入域声明时覆盖原有域声明
    /// </summary>
    [Test]
    public async Task BindRealm_ReplacesExistingRealmClaim()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FurionDefaults.RealmClaimType, "spoofed"), new Claim(ClaimTypes.NameIdentifier, "1")], "furion"));

        var bound = FurionAuthenticationRealms.BindRealm(principal, "furion-marketplace");

        await Assert.That(bound.FindAll(FurionDefaults.RealmClaimType).Count()).IsEqualTo(1);
        await Assert.That(bound.FindFirst(FurionDefaults.RealmClaimType)!.Value).IsEqualTo("furion-marketplace");
        await Assert.That(bound.FindFirst(ClaimTypes.NameIdentifier)!.Value).IsEqualTo("1");
    }

    /// <summary>
    /// 验证未声明接受域时只接受宿主域
    /// </summary>
    [Test]
    public async Task ResolveAccepted_NoDeclaration_AcceptsHostRealmOnly()
    {
        var accepted = FurionAuthenticationRealms.ResolveAccepted([], "furion-marketplace", FurionDefaults.DefaultHostRealmPluginId);

        await Assert.That(FurionAuthenticationRealms.Accepts(accepted, FurionDefaults.DefaultHostRealmPluginId)).IsTrue();
        await Assert.That(FurionAuthenticationRealms.Accepts(accepted, "furion-marketplace")).IsFalse();
    }

    /// <summary>
    /// 验证本域与显式域声明解析
    /// </summary>
    [Test]
    public async Task ResolveAccepted_ExpandsHostSelfAndExplicitRealms()
    {
        var accepted = FurionAuthenticationRealms.ResolveAccepted([new FurionRealmAttribute(FurionRealmAttribute.Self, "partner-realm")], "furion-marketplace", FurionDefaults.DefaultHostRealmPluginId);

        await Assert.That(FurionAuthenticationRealms.Accepts(accepted, "furion-marketplace")).IsTrue();
        await Assert.That(FurionAuthenticationRealms.Accepts(accepted, "partner-realm")).IsTrue();
        await Assert.That(FurionAuthenticationRealms.Accepts(accepted, FurionDefaults.DefaultHostRealmPluginId)).IsFalse();
    }

    /// <summary>
    /// 验证通配声明接受任意域
    /// </summary>
    [Test]
    public async Task ResolveAccepted_AnyDeclaration_AcceptsEveryRealm()
    {
        var accepted = FurionAuthenticationRealms.ResolveAccepted([new FurionRealmAttribute(FurionRealmAttribute.Any)], null, FurionDefaults.DefaultHostRealmPluginId);

        await Assert.That(FurionAuthenticationRealms.Accepts(accepted, "furion-marketplace")).IsTrue();
        await Assert.That(FurionAuthenticationRealms.Accepts(accepted, FurionDefaults.DefaultHostRealmPluginId)).IsTrue();
    }

    /// <summary>
    /// 验证配置的宿主域用于默认接受域与 host 声明
    /// </summary>
    [Test]
    public async Task ResolveAccepted_CustomHostRealm_UsedForDefaultAndHostDeclaration()
    {
        var byDefault = FurionAuthenticationRealms.ResolveAccepted([], "furion-marketplace", "acme-auth");
        var byHost = FurionAuthenticationRealms.ResolveAccepted([new FurionRealmAttribute(FurionRealmAttribute.Host)], "furion-marketplace", "acme-auth");

        await Assert.That(FurionAuthenticationRealms.Accepts(byDefault, "acme-auth")).IsTrue();
        await Assert.That(FurionAuthenticationRealms.Accepts(byDefault, FurionDefaults.DefaultHostRealmPluginId)).IsFalse();
        await Assert.That(FurionAuthenticationRealms.Accepts(byHost, "acme-auth")).IsTrue();
    }

    /// <summary>
    /// 验证主体缺少域声明时使用配置的宿主域
    /// </summary>
    [Test]
    public async Task ResolveRealm_MissingClaim_UsesConfiguredHostRealm()
    {
        await Assert.That(FurionAuthenticationRealms.ResolveRealm(new ClaimsPrincipal(), "acme-auth")).IsEqualTo("acme-auth");
    }

    /// <summary>
    /// 验证宿主域认证方式按签发域过滤
    /// </summary>
    [Test]
    public async Task FilterHostProviders_ReturnsOnlyHostRealmEntries()
    {
        var entries = new[]
        {
            Registration("furion-identity", "furion-identity"),
            Registration("github", "furion-identity"),
            Registration("furion-marketplace", "furion-marketplace")
        };

        var selected = FurionAuthenticationRealms.FilterHostProviders(entries, "furion-identity", ["furion-identity", "furion-marketplace"]);

        await Assert.That(selected.Select(static entry => entry.PluginId)).IsEquivalentTo(["furion-identity", "github"]);
    }

    /// <summary>
    /// 验证默认宿主域无直接提供方时按唯一守门提供方回退
    /// </summary>
    [Test]
    public async Task FilterHostProviders_DefaultRealmWithoutDirectEntry_UsesSingleGateOwner()
    {
        var entries = new[] { Registration("acme-minimal-identity", "acme-minimal-identity") };

        var selected = FurionAuthenticationRealms.FilterHostProviders(entries, FurionDefaults.DefaultHostRealmPluginId, ["acme-minimal-identity"]);
        var multiple = FurionAuthenticationRealms.FilterHostProviders(entries, FurionDefaults.DefaultHostRealmPluginId, ["acme-minimal-identity", "other-gate"]);

        await Assert.That(selected.Select(static entry => entry.PluginId)).IsEquivalentTo(["acme-minimal-identity"]);
        await Assert.That(multiple).IsEmpty();
    }

    /// <summary>
    /// 验证宿主域标识从安全选项读取
    /// </summary>
    [Test]
    public async Task ResolveHostRealm_ReadsSecurityOption()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new FurionOptions { Security = new FurionSecurityOptions { HostRealmPluginId = "acme-auth" } });
        using var provider = services.BuildServiceProvider();

        await Assert.That(FurionAuthenticationRealms.ResolveHostRealm(provider)).IsEqualTo("acme-auth");
        await Assert.That(FurionAuthenticationRealms.ResolveHostRealm(null)).IsEqualTo(FurionDefaults.DefaultHostRealmPluginId);
    }

    /// <summary>
    /// 验证端点未声明接受域时拒绝插件域令牌
    /// </summary>
    [Test]
    public async Task Authorization_HostEndpoint_RejectsPluginRealmToken()
    {
        var context = await AuthorizeAsync("furion-marketplace", "furion-marketplace", []);

        await Assert.That(context.HasSucceeded).IsFalse();
    }

    /// <summary>
    /// 验证端点声明本域时接受插件域令牌
    /// </summary>
    [Test]
    public async Task Authorization_SelfRealmEndpoint_AcceptsPluginRealmToken()
    {
        var context = await AuthorizeAsync("furion-marketplace", "furion-marketplace", [new FurionRealmAttribute(FurionRealmAttribute.Self)]);

        await Assert.That(context.HasSucceeded).IsTrue();
    }

    /// <summary>
    /// 验证配置宿主域后默认端点接受该域令牌
    /// </summary>
    [Test]
    public async Task Authorization_ConfiguredHostRealm_AcceptsConfiguredHostToken()
    {
        var context = await AuthorizeAsync("acme-auth", "furion-marketplace", [], "acme-auth");

        await Assert.That(context.HasSucceeded).IsTrue();
    }

    /// <summary>
    /// 验证端点声明本域时拒绝宿主域令牌
    /// </summary>
    [Test]
    public async Task Authorization_SelfRealmEndpoint_RejectsHostRealmToken()
    {
        var context = await AuthorizeAsync(FurionDefaults.DefaultHostRealmPluginId, "furion-marketplace", [new FurionRealmAttribute(FurionRealmAttribute.Self)]);

        await Assert.That(context.HasSucceeded).IsFalse();
    }

    /// <summary>
    /// 构造带指定签发方的 JWT 形状令牌
    /// </summary>
    /// <param name="payload">载荷对象</param>
    /// <returns>三段式令牌串</returns>
    private static string BuildToken(object payload)
    {
        var header = Base64Url.EncodeToString(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\"}"));
        var body = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload)));
        return header + "." + body + ".signature";
    }

    /// <summary>
    /// 构造认证方式登记信息
    /// </summary>
    /// <param name="pluginId">认证方式插件标识</param>
    /// <param name="tokenAuthorityPluginId">令牌签发域插件标识</param>
    /// <returns>认证方式登记信息</returns>
    private static FurionAuthenticationProviderRegistration Registration(string pluginId, string tokenAuthorityPluginId) =>
        new(pluginId, pluginId, false, false, null, tokenAuthorityPluginId);

    /// <summary>
    /// 执行单条端点的 Furion 授权判定
    /// </summary>
    /// <param name="realm">令牌所属域</param>
    /// <param name="endpointPluginId">端点归属插件标识</param>
    /// <param name="extra">附加端点元数据</param>
    /// <param name="hostRealm">宿主域标识，空时使用默认值</param>
    /// <returns>授权上下文</returns>
    private static async Task<AuthorizationHandlerContext> AuthorizeAsync(string realm, string endpointPluginId, object[] extra, string? hostRealm = null)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FurionDefaults.RealmClaimType, realm)], "furion"))
        };
        if (hostRealm is not null)
        {
            var services = new ServiceCollection();
            services.AddSingleton(new FurionOptions { Security = new FurionSecurityOptions { HostRealmPluginId = hostRealm } });
            http.RequestServices = services.BuildServiceProvider();
        }
        var metadata = new List<object> { new FurionPluginEndpointMetadata(endpointPluginId) };
        metadata.AddRange(extra);
        http.SetEndpoint(new Endpoint(static _ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test"));
        var handler = new FurionAuthorizationHandler(new HttpContextAccessor { HttpContext = http }, NullLogger<FurionAuthorizationHandler>.Instance);
        var context = new AuthorizationHandlerContext([FurionAuthorizationRequirement.Instance], http.User, null);
        await handler.HandleAsync(context);
        return context;
    }
}
