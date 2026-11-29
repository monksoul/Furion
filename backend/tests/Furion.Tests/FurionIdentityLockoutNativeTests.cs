// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 身份插件原生账号锁定的端到端测试
/// </summary>
/// <remarks>
/// 连续失败达到配置阈值后，正确的口令也必须被 401 拒绝，直到锁定窗口结束。
/// 修复前 Identity 原生锁定被关闭，正确口令会直接放行。
/// </remarks>
public sealed class FurionIdentityLockoutNativeTests
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string PluginId = "furion-identity";

    /// <summary>
    /// 固定令牌签名密钥
    /// </summary>
    private const string SigningSecret = "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=";

    /// <summary>
    /// 锁定后正确口令仍返回 401
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NativeLockout_CorrectPasswordWhileLocked_ReturnsUnauthorized(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            $$"""
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "{{SigningSecret}}", "LockoutMaxFailedAccessAttempts": 3, "LockoutDurationMinutes": 5 } } } }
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
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            await host.StartAsync("http://127.0.0.1:0", cancellationToken);
            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
            var password = TestHelpers.ReadInitialAdminPassword(contentRoot);

            for (var attempt = 0; attempt < 3; attempt++)
            {
                using var wrong = await PostLoginAsync(client, "furion", "Wrong!1", cancellationToken);
                await Assert.That(wrong.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            }

            using var locked = await PostLoginAsync(client, "furion", password, cancellationToken);
            await Assert.That(locked.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized).Because("the native lockout must reject the correct password while the account is locked.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 提交登录请求
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="username">用户名</param>
    /// <param name="password">口令</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>登录响应</returns>
    private static Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string username, string password, CancellationToken cancellationToken)
        => client.PostAsync(
            $"/furion/auth/{PluginId}/login",
            new StringContent($"{{\"username\":\"{username}\",\"password\":\"{password}\"}}", Encoding.UTF8, "application/json"),
            cancellationToken);
}
