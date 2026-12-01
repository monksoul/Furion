// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 请求边界加固测试
/// </summary>
/// <remarks>
/// 转发头按可信回环代理还原客户端地址，浏览器前缀 Cookie 不被改写。
/// 插件调用路径中的编码点段逃逸被拒绝。
/// </remarks>
public sealed class FurionSecurityHardeningTests
{
    /// <summary>
    /// 验证可信回环代理的转发头还原客户端地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ForwardedHeaders_TrustedLoopbackProxy_RestoresClientAddress(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            Args = ["--urls", "http://127.0.0.1:0"]
        });
        builder.AddFurion(options => options.PluginHost.DeveloperScanEnabled = false);
        await using var app = builder.Build();
        app.UseFurion();
        app.MapGet("/probe", static (HttpContext context) => Results.Text(context.Connection.RemoteIpAddress?.ToString() ?? "none"));
        await app.StartAsync(cancellationToken);

        try
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, app.Urls.First() + "/probe");
            request.Headers.Add("X-Forwarded-For", "203.0.113.7");
            request.Headers.Add("X-Forwarded-Proto", "https");
            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(body).IsEqualTo("203.0.113.7");
        }
        finally
        {
            await app.StopAsync(cancellationToken);
        }
    }

    /// <summary>
    /// 验证受浏览器前缀约束的 Cookie 不被改写
    /// </summary>
    [Test]
    public async Task RewriteCookiePath_BrowserConstrainedPrefix_LeavesCookieUntouched()
    {
        const string host = "__Host-session=abc; Path=/; Secure; HttpOnly";
        const string secure = "__Secure-session=abc; Path=/; Secure";

        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteCookiePath(host, "/furion/demo")).IsEqualTo(host);
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteCookiePath(secure, "/furion/demo")).IsEqualTo(secure);
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc", "/furion/demo")).IsEqualTo("session=abc; Path=/furion/demo");
    }

    /// <summary>
    /// 验证编码点段逃逸在 Uri 归一化之后仍被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SendAsync_EncodedTraversal_Throws(CancellationToken cancellationToken)
    {
        var handler = new StubHandler();
        var client = new FurionPluginEndpointClient(
            static id => "furion/" + id,
            "caller",
            "http://localhost",
            new HttpClient(handler),
            new FurionPluginCallKey(),
            new FurionPluginCallDepth(),
            new FurionTenant(),
            TimeProvider.System,
            1024 * 1024,
            1024 * 1024);

        await Assert.That(async () => await client.SendAsync("demo", new HttpRequestMessage(HttpMethod.Get, "%2e%2e/escape"), HttpCompletionOption.ResponseContentRead, cancellationToken)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 恒返回成功响应的处理器
    /// </summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }
}
