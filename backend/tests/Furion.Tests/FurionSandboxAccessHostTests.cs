// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 管理控制台经访问管理面契约读写身份域的端到端测试
/// </summary>
/// <remarks>
/// 真实宿主里装身份插件与管理控制台插件。
/// 控制台端点不识别具体插件，用户与角色读写经契约交给提供方。
/// 权限目录由大脑汇总两个插件的声明。
/// </remarks>
public sealed class FurionSandboxAccessHostTests
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string IdentityPluginId = "furion-identity";

    /// <summary>
    /// 管理控制台插件标识
    /// </summary>
    private const string SandboxPluginId = "furion-sandbox";

    /// <summary>
    /// 验证控制台经契约完成用户与角色的完整读写
    /// </summary>
    /// <remarks>
    /// 初始管理员首次登录带强制改密标记，权限检查在改密前一律拒绝。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AccessSurface_OnRealHost_ReadsAndWritesThroughProvider(CancellationToken cancellationToken)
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
            await using (var identityPackage = await TestHelpers.PackStagingAsync(IdentityPluginId, cancellationToken: cancellationToken))
            {
                await Assert.That(await host.Registry.TryInstallBundledAsync(identityPackage, cancellationToken)).IsTrue();
            }

            await using (var sandboxPackage = await TestHelpers.PackStagingAsync(SandboxPluginId, cancellationToken: cancellationToken))
            {
                await Assert.That(await host.Registry.TryInstallBundledAsync(sandboxPackage, cancellationToken)).IsTrue();
            }

            await host.StartAsync(cancellationToken: cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
            var accessToken = await SignInAsync(client, contentRoot, cancellationToken);

            using var status = await SendAsync(client, HttpMethod.Get, "/furion/access", accessToken, null, cancellationToken);
            await Assert.That(status.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using (var document = JsonDocument.Parse(await status.Content.ReadAsStringAsync(cancellationToken)))
            {
                await Assert.That(document.RootElement.GetProperty("available").GetBoolean()).IsTrue();
                await Assert.That(document.RootElement.GetProperty("providerPluginId").GetString()).IsEqualTo(IdentityPluginId);
            }

            using var catalog = await SendAsync(client, HttpMethod.Get, "/furion/access/permissions", accessToken, null, cancellationToken);
            await Assert.That(catalog.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var declared = ReadCodes(await catalog.Content.ReadAsStringAsync(cancellationToken));
            await Assert.That(declared).Contains("furion-sandbox.access.view");
            await Assert.That(declared).Contains("furion-sandbox.access.manage");
            await Assert.That(declared).Contains("furion-identity.users.view");
            await Assert.That(declared).Contains("furion-identity.roles.manage");

            using var users = await SendAsync(client, HttpMethod.Get, "/furion/access/users", accessToken, null, cancellationToken);
            await Assert.That(users.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using (var document = JsonDocument.Parse(await users.Content.ReadAsStringAsync(cancellationToken)))
            {
                await Assert.That(document.RootElement.EnumerateArray()
                    .Select(static item => item.GetProperty("username").GetString())).Contains("furion");
            }

            using var createdUser = await SendAsync(client, HttpMethod.Post, "/furion/access/users", accessToken,
                JsonSerializer.Serialize(new { username = "console-operator", displayName = "Console Operator", email = (string?)null, password = "Passw0rd!2026" }),
                cancellationToken);
            await Assert.That(createdUser.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var userId = ReadCreatedId(await createdUser.Content.ReadAsStringAsync(cancellationToken));

            using var foundUser = await SendAsync(client, HttpMethod.Get, $"/furion/access/users/{userId}", accessToken, null, cancellationToken);
            await Assert.That(foundUser.StatusCode).IsEqualTo(HttpStatusCode.OK);

            using var createdRole = await SendAsync(client, HttpMethod.Post, "/furion/access/roles", accessToken,
                JsonSerializer.Serialize(new { name = "console-readers", description = "Console readers" }),
                cancellationToken);
            await Assert.That(createdRole.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var roleId = ReadCreatedId(await createdRole.Content.ReadAsStringAsync(cancellationToken));

            using var granted = await SendAsync(client, HttpMethod.Put, $"/furion/access/roles/{roleId}/permissions", accessToken,
                JsonSerializer.Serialize(new { permissions = new[] { "furion-sandbox.access.view" } }),
                cancellationToken);
            await Assert.That(granted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);

            using var rolePermissions = await SendAsync(client, HttpMethod.Get, $"/furion/access/roles/{roleId}/permissions", accessToken, null, cancellationToken);
            await Assert.That(rolePermissions.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using (var document = JsonDocument.Parse(await rolePermissions.Content.ReadAsStringAsync(cancellationToken)))
            {
                await Assert.That(document.RootElement.EnumerateArray().Select(static item => item.GetString()!).ToArray())
                    .IsEquivalentTo(["furion-sandbox.access.view"], CollectionOrdering.Matching);
            }

            using var assigned = await SendAsync(client, HttpMethod.Put, $"/furion/access/users/{userId}/roles", accessToken,
                JsonSerializer.Serialize(new { roleIds = new[] { roleId } }),
                cancellationToken);
            await Assert.That(assigned.StatusCode).IsEqualTo(HttpStatusCode.NoContent);

            using var userRoles = await SendAsync(client, HttpMethod.Get, $"/furion/access/users/{userId}/roles", accessToken, null, cancellationToken);
            await Assert.That(userRoles.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using (var document = JsonDocument.Parse(await userRoles.Content.ReadAsStringAsync(cancellationToken)))
            {
                await Assert.That(document.RootElement.EnumerateArray().Select(static item => item.GetString()!).ToArray())
                    .IsEquivalentTo([roleId], CollectionOrdering.Matching);
            }

            using var rejected = await SendAsync(client, HttpMethod.Put, $"/furion/access/roles/{roleId}/permissions", accessToken,
                JsonSerializer.Serialize(new { permissions = new[] { "acme.not.declared" } }),
                cancellationToken);
            await Assert.That(rejected.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync(cancellationToken));
            await Assert.That(problem.RootElement.GetProperty("code").GetString()).IsEqualTo("furion-identity.role.permission_invalid");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 登录初始管理员并完成强制改密
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="contentRoot">内容根目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可用于管理端点的访问令牌</returns>
    private static async Task<string> SignInAsync(HttpClient client, string contentRoot, CancellationToken cancellationToken)
    {
        var currentPassword = TestHelpers.ReadInitialAdminPassword(contentRoot);
        using var login = await client.PostAsync(
            $"/furion/auth/{IdentityPluginId}/login",
            new StringContent(JsonSerializer.Serialize(new { username = "furion", password = currentPassword }), Encoding.UTF8, "application/json"),
            cancellationToken);
        await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
        using var loginDocument = JsonDocument.Parse(await login.Content.ReadAsStringAsync(cancellationToken));
        var firstToken = loginDocument.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
        await Assert.That(string.IsNullOrWhiteSpace(firstToken)).IsFalse();

        const string newPassword = "Furion!Check9-2026";
        using var change = await SendAsync(client, HttpMethod.Post, $"/furion/{IdentityPluginId}/profile/password", firstToken!,
            JsonSerializer.Serialize(new { currentPassword, newPassword }),
            cancellationToken);
        await Assert.That(change.StatusCode).IsEqualTo(HttpStatusCode.NoContent);

        using var relogin = await client.PostAsync(
            $"/furion/auth/{IdentityPluginId}/login",
            new StringContent(JsonSerializer.Serialize(new { username = "furion", password = newPassword }), Encoding.UTF8, "application/json"),
            cancellationToken);
        await Assert.That(relogin.StatusCode).IsEqualTo(HttpStatusCode.OK);
        using var reloginDocument = JsonDocument.Parse(await relogin.Content.ReadAsStringAsync(cancellationToken));
        var accessToken = reloginDocument.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
        await Assert.That(string.IsNullOrWhiteSpace(accessToken)).IsFalse();
        return accessToken!;
    }

    /// <summary>
    /// 发送带令牌的请求
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="method">请求方法</param>
    /// <param name="path">请求路径</param>
    /// <param name="accessToken">访问令牌</param>
    /// <param name="body">请求体，没有时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应</returns>
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string accessToken, string? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// 读取权限目录里的完整权限码
    /// </summary>
    /// <param name="json">响应体</param>
    /// <returns>完整权限码清单</returns>
    private static string[] ReadCodes(string json)
    {
        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.EnumerateArray().Select(static item => item.GetProperty("code").GetString()!)];
    }

    /// <summary>
    /// 读取新建实体的标识
    /// </summary>
    /// <param name="json">响应体</param>
    /// <returns>实体标识</returns>
    private static string ReadCreatedId(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("id").GetString()!;
    }
}
