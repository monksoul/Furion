// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 第三方跳转式登录的端到端测试
/// </summary>
/// <remarks>
/// 用只实现身份契约的最小插件走完挑战、回调、令牌签发与当前用户读取。
/// </remarks>
public sealed class FurionExternalLoginEndToEndTests
{
    /// <summary>
    /// 最小身份插件标识
    /// </summary>
    private const string PluginId = "acme-minimal-identity";

    /// <summary>
    /// 验证挑战、回调、令牌与当前用户完整链路
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChallengeCallback_IssuesTokenAndAuthenticatesCurrentUser(CancellationToken cancellationToken)
    {
        using var host = TestHelpers.CreateApp();
        await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
        await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
        await host.StartAsync("http://127.0.0.1:0", cancellationToken);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };

        using var challenge = await client.GetAsync($"/furion/auth/{PluginId}/challenge", cancellationToken);
        await Assert.That(challenge.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found).IsTrue().Because($"challenge returned {challenge.StatusCode}");
        var location = challenge.Headers.Location;
        await Assert.That(location).IsNotNull();
        await Assert.That(location!.Host).IsEqualTo("minimal-idp.example");
        await Assert.That(location.Query).Contains("code_challenge=");
        await Assert.That(location.Query).Contains("code_challenge_method=S256");
        var state = ExtractState(location);
        await Assert.That(string.IsNullOrWhiteSpace(state)).IsFalse();

        var callbackUrl = $"/furion/auth/{PluginId}/callback?state={Uri.EscapeDataString(state)}";
        using var callback = await client.GetAsync(callbackUrl, cancellationToken);
        await Assert.That(callback.StatusCode).IsEqualTo(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await callback.Content.ReadAsStringAsync(cancellationToken));
        var accessToken = document.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
        await Assert.That(string.IsNullOrWhiteSpace(accessToken)).IsFalse();
        await Assert.That(document.RootElement.GetProperty("username").GetString()).IsEqualTo("minimal");

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var me = await client.SendAsync(meRequest, cancellationToken);
        await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var meBody = await me.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(meBody).Contains("minimal");
        await Assert.That(meBody).Contains("\"mustChangePassword\":false");

        using var replay = await client.GetAsync(callbackUrl, cancellationToken);
        await Assert.That(replay.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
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
            var separator = pair.IndexOf('=');
            if (separator > 0 && string.Equals(pair[..separator], "state", StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString(pair[(separator + 1)..]);
            }
        }

        return string.Empty;
    }
}
