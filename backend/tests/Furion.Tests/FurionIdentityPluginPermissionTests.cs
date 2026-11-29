// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 身份插件权限目录的端到端测试
/// </summary>
/// <remarks>
/// 真实宿主里权限目录的数据由大脑扫描面下发，不依赖插件拿到别的插件的程序集。
/// 拿不到程序集句柄时目录不得静默变空。
/// </remarks>
public sealed class FurionIdentityPluginPermissionTests
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string PluginId = "furion-identity";

    /// <summary>
    /// 验证真实宿主里权限目录非空且含身份插件声明的权限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ListPermissions_ActiveIdentityPlugin_ReturnsDeclaredPermissions(CancellationToken cancellationToken)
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
            using var host = TestHelpers.CreateApp(contentRoot, environmentName: "Development");
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            await host.StartAsync(cancellationToken: cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
            using var login = await client.PostAsync(
                $"/furion/auth/{PluginId}/login",
                new StringContent($"{{\"username\":\"furion\",\"password\":\"{TestHelpers.ReadInitialAdminPassword(contentRoot)}\"}}", Encoding.UTF8, "application/json"),
                cancellationToken);
            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using var loginDocument = JsonDocument.Parse(await login.Content.ReadAsStringAsync(cancellationToken));
            var accessToken = loginDocument.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
            await Assert.That(string.IsNullOrWhiteSpace(accessToken)).IsFalse();

            using var request = new HttpRequestMessage(HttpMethod.Get, $"/furion/{PluginId}/roles/permissions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await client.SendAsync(request, cancellationToken);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var declared = document.RootElement.EnumerateArray()
                .Select(static item => item.GetProperty("permission").GetString())
                .ToArray();
            await Assert.That(declared).IsNotEmpty();
            await Assert.That(declared).Contains("furion-identity.roles.view");
            await Assert.That(declared).Contains("furion-identity.roles.manage");
            await Assert.That(declared).Contains("furion-identity.users.view");
            await Assert.That(declared).Contains("furion-identity.users.manage");
            await Assert.That(declared).Contains("furion-identity.audits.view");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
