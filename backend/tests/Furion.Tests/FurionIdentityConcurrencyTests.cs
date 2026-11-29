// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 身份插件认证守门并发测试
/// </summary>
/// <remarks>
/// 守门按请求作用域解析，并发鉴权时每个请求各用一个 DbContext。
/// 两个并发请求不得共用同一个守门实例。
/// </remarks>
public sealed class FurionIdentityConcurrencyTests
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string PluginId = "furion-identity";

    /// <summary>
    /// 并发鉴权请求数
    /// </summary>
    private const int ParallelRequests = 24;

    /// <summary>
    /// 验证守门按作用域解析且并发鉴权请求全部成功
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticatedRequests_UseScopedGate_SucceedInParallel(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            """
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=" } } } }
            """,
            cancellationToken);
        try
        {
            using var host = TestHelpers.CreateApp(
                contentRoot,
                options =>
                {
                    options.PluginHost.DeveloperScanEnabled = false;
                    options.PluginHost.DeveloperDirectory = null;
                },
                environmentName: "Development");
            await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            await AssertScopedGatePerRequestScopeAsync(host, cancellationToken);

            await host.StartAsync("http://127.0.0.1:0", cancellationToken);
            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };

            using var login = await client.PostAsync(
                $"/furion/auth/{PluginId}/login",
                new StringContent($"{{\"username\":\"furion\",\"password\":\"{TestHelpers.ReadInitialAdminPassword(contentRoot)}\"}}", Encoding.UTF8, "application/json"),
                cancellationToken);
            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync(cancellationToken));
            var accessToken = document.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
            await Assert.That(string.IsNullOrWhiteSpace(accessToken)).IsFalse();

            var requests = Enumerable.Range(0, ParallelRequests).Select(_ =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, "/furion/auth/me");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                return client.SendAsync(request, cancellationToken);
            }).ToArray();
            var responses = await Task.WhenAll(requests);
            try
            {
                await Assert.That(responses).All(response => response.StatusCode == HttpStatusCode.OK);
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证续期与登出只走声明归属的认证方式
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshAndLogout_ResolveOnlyDeclaredProvider(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            """
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=" } } } }
            """,
            cancellationToken);
        try
        {
            using var host = TestHelpers.CreateApp(
                contentRoot,
                options =>
                {
                    options.PluginHost.DeveloperScanEnabled = false;
                    options.PluginHost.DeveloperDirectory = null;
                },
                environmentName: "Development");
            await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            await host.StartAsync("http://127.0.0.1:0", cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
            using var login = await client.PostAsync(
                $"/furion/auth/{PluginId}/login",
                new StringContent($"{{\"username\":\"furion\",\"password\":\"{TestHelpers.ReadInitialAdminPassword(contentRoot)}\"}}", Encoding.UTF8, "application/json"),
                cancellationToken);
            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync(cancellationToken));
            var accessToken = document.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
            var refreshToken = document.RootElement.GetProperty("tokens").GetProperty("refreshToken").GetString();
            await Assert.That(string.IsNullOrWhiteSpace(refreshToken)).IsFalse();

            var refreshBody = "{\"refreshToken\":\"" + refreshToken + "\"}";
            using var foreignRefresh = await client.PostAsync(
                "/furion/auth/not-a-provider/refresh",
                new StringContent(refreshBody, Encoding.UTF8, "application/json"),
                cancellationToken);
            await Assert.That(foreignRefresh.StatusCode).IsEqualTo(HttpStatusCode.NotImplemented);

            using var refresh = await client.PostAsync(
                $"/furion/auth/{PluginId}/refresh",
                new StringContent(refreshBody, Encoding.UTF8, "application/json"),
                cancellationToken);
            await Assert.That(refresh.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using var refreshed = JsonDocument.Parse(await refresh.Content.ReadAsStringAsync(cancellationToken));
            var renewedToken = refreshed.RootElement.GetProperty("accessToken").GetString();
            await Assert.That(string.IsNullOrWhiteSpace(renewedToken)).IsFalse();

            using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, $"/furion/auth/{PluginId}/logout");
            logoutRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", renewedToken);
            using var logout = await client.SendAsync(logoutRequest, cancellationToken);
            await Assert.That(logout.StatusCode).IsEqualTo(HttpStatusCode.NoContent);

            using var afterLogoutRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/auth/me");
            afterLogoutRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", renewedToken);
            using var afterLogout = await client.SendAsync(afterLogoutRequest, cancellationToken);
            await Assert.That(afterLogout.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 断言两个并发请求作用域解析到不同的守门实例
    /// </summary>
    /// <remarks>
    /// 守门随请求作用域解析并持有请求级数据库上下文，两个并发请求不得共用同一实例。
    /// </remarks>
    /// <param name="host">测试宿主</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertScopedGatePerRequestScopeAsync(TestHelpers.FurionTestApp host, CancellationToken cancellationToken)
    {
        using var first = host.DynamicRegistry.CreateScope();
        using var second = host.DynamicRegistry.CreateScope();
        var firstTask = Task.Run(() => first.ServiceProvider.GetService(typeof(IFurionAuthenticationGate)), cancellationToken);
        var secondTask = Task.Run(() => second.ServiceProvider.GetService(typeof(IFurionAuthenticationGate)), cancellationToken);
        var gates = await Task.WhenAll(firstTask, secondTask).WaitAsync(cancellationToken);

        await Assert.That(gates[0]).IsNotNull();
        await Assert.That(gates[1]).IsNotNull();
        await Assert.That(gates[1]).IsNotSameReferenceAs(gates[0]);
    }

    /// <summary>
    /// 验证刷新令牌端点不占用登录限流额度
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RefreshEndpoint_DoesNotConsumeLoginRateLimit(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            """
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=" } } } }
            """,
            cancellationToken);
        try
        {
            using var host = TestHelpers.CreateApp(
                contentRoot,
                options =>
                {
                    options.PluginHost.DeveloperScanEnabled = false;
                    options.PluginHost.DeveloperDirectory = null;
                    options.RequestSecurity.IpRateLimitPermitLimit = 2;
                    options.RequestSecurity.IpRateLimitWindow = TimeSpan.FromMinutes(1);
                },
                environmentName: "Development");
            await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            await host.StartAsync("http://127.0.0.1:0", cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
            for (var attempt = 0; attempt < 3; attempt++)
            {
                using var refresh = await client.PostAsync(
                    $"/furion/auth/{PluginId}/refresh",
                    new StringContent("{\"refreshToken\":\"invalid\"}", Encoding.UTF8, "application/json"),
                    cancellationToken);
                await Assert.That(refresh.StatusCode).IsNotEqualTo(HttpStatusCode.TooManyRequests);
            }

            HttpStatusCode? limited = null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                using var login = await client.PostAsync(
                    $"/furion/auth/{PluginId}/login",
                    new StringContent("{\"username\":\"furion\",\"password\":\"wrong\"}", Encoding.UTF8, "application/json"),
                    cancellationToken);
                limited = login.StatusCode;
            }

            await Assert.That(limited).IsEqualTo(HttpStatusCode.TooManyRequests);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 把测试输出下的插件暂存目录用真实打包器打成插件包
    /// </summary>
    /// <param name="stagingFolder">暂存目录名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    private static Task<MemoryStream> PackStagingAsync(string stagingFolder, CancellationToken cancellationToken)
        => TestHelpers.PackStagingAsync(stagingFolder, cancellationToken: cancellationToken);
}
