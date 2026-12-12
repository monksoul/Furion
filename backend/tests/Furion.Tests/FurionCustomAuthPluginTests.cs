// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Net;
using System.Net.Http.Headers;

namespace Furion.Tests;

/// <summary>
/// 插件自定义身份验证测试
/// </summary>
public sealed class FurionCustomAuthPluginTests
{
    /// <summary>
    /// 测试插件标识
    /// </summary>
    private const string PluginId = "custom-auth-plugin";

    /// <summary>
    /// 验证 <c>Cookie</c> 登录态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Cookie_LoginAndReadUser(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        try
        {
            using var client = CreateClient(app);

            var login = await client.GetAsync($"/furion/{PluginId}/auth/cookie/login?user=cookie-user", cancellationToken);
            var me = await client.GetAsync($"/furion/{PluginId}/auth/cookie/me", cancellationToken);

            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await me.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("cookie-user");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证 <c>Session</c> 登录态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Session_LoginAndReadUser(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        try
        {
            using var client = CreateClient(app);

            var login = await client.GetAsync($"/furion/{PluginId}/auth/session/login?user=session-user", cancellationToken);
            var me = await client.GetAsync($"/furion/{PluginId}/auth/session/me", cancellationToken);

            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await me.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("session-user");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证 <c>JWT</c> 签发与校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Jwt_IssueAndReadUser_RejectsInvalidToken(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        try
        {
            using var client = CreateClient(app);

            var token = await client.GetStringAsync($"/furion/{PluginId}/auth/jwt/token?user=jwt-user", cancellationToken);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var me = await client.GetAsync($"/furion/{PluginId}/auth/jwt/me", cancellationToken);
            await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await me.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("jwt-user");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-token");
            var invalid = await client.GetAsync($"/furion/{PluginId}/auth/jwt/me", cancellationToken);
            await Assert.That(invalid.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证卸载插件会回收登录态服务与装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_AfterLogin_LeavesNoResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        try
        {
            using var client = CreateClient(app);
            await client.GetAsync($"/furion/{PluginId}/auth/cookie/login?user=residue-user", cancellationToken);
            await client.GetAsync($"/furion/{PluginId}/auth/session/login?user=residue-user", cancellationToken);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await TestHelpers.WaitForUnloadAsync(loadContext, TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(loadContext.IsAlive).IsFalse().Because("The custom authentication plugin load context must be collected after uninstall.");
            using var removed = await client.GetAsync($"/furion/{PluginId}/auth/cookie/me", cancellationToken);
            await Assert.That(removed.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 创建保存 <c>Cookie</c> 的测试客户端
    /// </summary>
    /// <param name="app">测试宿主</param>
    /// <returns>HTTP 客户端</returns>
    private static HttpClient CreateClient(WebApplication app)
    {
        var handler = new HttpClientHandler
        {
            UseCookies = true,
            CookieContainer = new CookieContainer(),
            AllowAutoRedirect = false
        };
        return new HttpClient(handler)
        {
            BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app))
        };
    }
}
