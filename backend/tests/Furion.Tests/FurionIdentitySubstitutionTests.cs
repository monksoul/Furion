// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 最小身份插件零改动替换的验收测试
/// </summary>
/// <remarks>
/// 宿主与管理台保持通用装配，只装一个只实现身份契约的最小插件。
/// 装完仍能登录并读取当前用户。
/// </remarks>
public sealed class FurionIdentitySubstitutionTests
{
    /// <summary>
    /// 最小身份插件标识
    /// </summary>
    private const string PluginId = "acme-minimal-identity";

    /// <summary>
    /// 验证最小身份插件经登录入口完成登录与当前用户读取，宿主与管理台零改动
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MinimalIdentityPlugin_ReplacesIdentityWithoutHostOrConsoleChanges(CancellationToken cancellationToken)
    {
        using var host = TestHelpers.CreateApp();
        await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
        await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

        await host.StartAsync("http://127.0.0.1:0", cancellationToken);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };

        var providers = await client.GetStringAsync("/furion/auth/providers", cancellationToken);
        await Assert.That(providers).Contains(PluginId);

        using var login = await client.PostAsync(
            $"/furion/auth/{PluginId}/login",
            new StringContent("{\"username\":\"minimal\",\"password\":\"minimal\"}", Encoding.UTF8, "application/json"),
            cancellationToken);
        await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync(cancellationToken));
        await Assert.That(document.RootElement.EnumerateObject().Select(static property => property.Name))
            .IsEquivalentTo(["tokens", "username", "displayName", "roles"])
            .Because("The login wire body must keep exactly the four fields the frontend parses.");
        await Assert.That(document.RootElement.GetProperty("username").GetString()).IsEqualTo("minimal");
        await Assert.That(document.RootElement.GetProperty("displayName").GetString()).IsEqualTo("Minimal User");
        await Assert.That(document.RootElement.GetProperty("roles").GetArrayLength()).IsEqualTo(0);
        var accessToken = document.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
        await Assert.That(string.IsNullOrWhiteSpace(accessToken)).IsFalse();

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var me = await client.SendAsync(meRequest, cancellationToken);
        await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await me.Content.ReadAsStringAsync(cancellationToken)).Contains("minimal");

        using var anonymous = await client.GetAsync("/furion/auth/me", cancellationToken);
        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        using var malformedLogin = await client.PostAsync(
            $"/furion/auth/{PluginId}/login",
            new StringContent("{not-json", Encoding.UTF8, "application/json"),
            cancellationToken);
        await Assert.That(malformedLogin.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await malformedLogin.Content.ReadAsStringAsync(cancellationToken)).Contains("authentication.invalid_request");

        using var badLogin = await client.PostAsync(
            $"/furion/auth/{PluginId}/login",
            new StringContent("{\"username\":\"minimal\",\"password\":\"wrong\"}", Encoding.UTF8, "application/json"),
            cancellationToken);
        await Assert.That(badLogin.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// 验证已激活认证方式在接口文档里展开为带精确请求体类型的具体登录端点，后备路径不出现在文档里
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActiveProvider_LoginOperationIsDocumentedWithDeclaredRequestType(CancellationToken cancellationToken)
    {
        var testToken = cancellationToken;
        using var host = TestHelpers.CreateApp();
        await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
        await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
        await host.StartAsync("http://127.0.0.1:0", cancellationToken);

        var logins = host.App.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items
            .SelectMany(static group => group.Items)
            .Where(static description => description.HttpMethod == "POST" && description.RelativePath is not null)
            .ToList();

        var concrete = (await Assert.That(logins).HasSingleItem(description => "/" + description.RelativePath == $"/furion/auth/{PluginId}/login"))!;
        var body = (await Assert.That(concrete.ParameterDescriptions).HasSingleItem(static parameter => parameter.Source == BindingSource.Body))!;
        await Assert.That(body.Type.Name).IsEqualTo("MinimalCredentials");

        await Assert.That(logins).DoesNotContain(static description => "/" + description.RelativePath == "/furion/auth/{provider}/login");
        await Assert.That(logins).DoesNotContain(static description => "/" + description.RelativePath == "/furion/auth/not-installed/login");

        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
        using var unknown = await client.PostAsync(
            "/furion/auth/not-installed/login",
            new StringContent("{}", Encoding.UTF8, "application/json"),
            cancellationToken);
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(await unknown.Content.ReadAsStringAsync(cancellationToken)).Contains("authentication.provider_not_found");
    }

    /// <summary>
    /// 把测试输出下的插件暂存目录用真实打包器打成插件包
    /// </summary>
    /// <param name="stagingFolder">暂存目录名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    private static Task<MemoryStream> PackStagingAsync(string stagingFolder, CancellationToken cancellationToken)
        => TestHelpers.PackStagingAsync(stagingFolder, cancellationToken: cancellationToken);

    /// <summary>
    /// 验证跳转式认证经同一入口完成挑战与回调，且防伪状态只能用一次
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MinimalIdentityPlugin_ChallengeCallback_SingleUseState(CancellationToken cancellationToken)
    {
        var testToken = cancellationToken;
        using var host = TestHelpers.CreateApp();
        await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
        await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
        await host.StartAsync("http://127.0.0.1:0", cancellationToken);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };

        using var challenge = await client.GetAsync($"/furion/auth/{PluginId}/challenge", cancellationToken);
        await Assert.That(challenge.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found).IsTrue().Because($"challenge returned {challenge.StatusCode}");
        var location = challenge.Headers.Location;
        await Assert.That(location).IsNotNull();
        await Assert.That(location.Query).Contains("code_challenge=");
        await Assert.That(location.Query).Contains("code_challenge_method=S256");
        var state = ExtractState(location);
        await Assert.That(string.IsNullOrWhiteSpace(state)).IsFalse();

        var callbackUrl = $"/furion/auth/{PluginId}/callback?state={Uri.EscapeDataString(state)}";
        using var callback = await client.GetAsync(callbackUrl, cancellationToken);
        await Assert.That(callback.StatusCode is HttpStatusCode.OK or HttpStatusCode.Redirect or HttpStatusCode.Found).IsTrue().Because($"callback returned {callback.StatusCode}");

        using var replay = await client.GetAsync(callbackUrl, cancellationToken);
        await Assert.That(replay.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Redirect or HttpStatusCode.Found)).IsTrue().Because($"replayed state returned {replay.StatusCode}");
    }

    /// <summary>
    /// 验证状态校验失败保留绑定 Cookie，挑战与回调都不缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MinimalIdentityPlugin_InvalidState_KeepsBindingCookieAndNoStore(CancellationToken cancellationToken)
    {
        var testToken = cancellationToken;
        using var host = TestHelpers.CreateApp();
        await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
        await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
        await host.StartAsync("http://127.0.0.1:0", cancellationToken);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };

        using var challenge = await client.GetAsync($"/furion/auth/{PluginId}/challenge", cancellationToken);
        await Assert.That(challenge.Headers.CacheControl?.NoStore).IsTrue().Because("challenge must not be cached");
        await Assert.That(handler.CookieContainer.GetAllCookies()).IsNotEmpty();

        using var callback = await client.GetAsync($"/furion/auth/{PluginId}/callback?state=invalid-state", cancellationToken);
        await Assert.That(callback.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(callback.Headers.CacheControl?.NoStore).IsTrue().Because("callback must not be cached");
        await Assert.That(handler.CookieContainer.GetAllCookies()).IsNotEmpty();
    }

    /// <summary>
    /// 从跳转地址里取防伪状态
    /// </summary>
    /// <param name="location">跳转地址</param>
    /// <returns>防伪状态，缺失时为空</returns>
    private static string ExtractState(Uri location)
    {
        foreach (var pair in location.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && string.Equals(parts[0], "state", StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }

        return string.Empty;
    }
}
