// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 身份插件用户名规范化查询的端到端测试
/// </summary>
/// <remarks>
/// 登录查询走用户表的规范化唯一索引，大小写不同仍命中同一账号。
/// </remarks>
public sealed class FurionIdentityNormalizedUsernameTests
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
    /// 大写用户名仍能登录成功
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Login_UppercaseUsername_MatchesNormalizedAccount(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            $$"""
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "{{SigningSecret}}" } } } }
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

            using var login = await client.PostAsync(
                $"/furion/auth/{PluginId}/login",
                new StringContent($"{{\"username\":\"furion\",\"password\":\"{password}\"}}", Encoding.UTF8, "application/json"),
                cancellationToken);

            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
