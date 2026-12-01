// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 未认证挑战与插件未处理异常的响应形态测试
/// </summary>
/// <remarks>
/// 未认证访问受保护端点都回写 401 问题详情，与宿主、插件无关。
/// 插件动作抛出的非业务异常不向调用方回显内部消息或堆栈。
/// </remarks>
public sealed class FurionAuthExceptionShapeTests
{
    /// <summary>
    /// 验证未认证回 401 问题详情，插件异常回 500 不泄露
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProtectedUnauthorized_ReturnsProblem401_AndPluginException_IsolationDoesNotLeak(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion();
        builder.Services.AddAuthorization(options => options.FallbackPolicy = options.GetPolicy(FurionDefaults.FurionPolicyName));
        var app = builder.Build();
        app.UseFurion();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        var baseUrl = app.Urls.First();

        var directory = TestHelpers.CreateTempDirectory();
        Assembly? assembly = null;
        AssemblyLoadContext? loadContext = null;
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "ShapeController.cs"), """
using System;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Furion.Mvc;

namespace ShapeTokenPlugin;

[FurionController]
public sealed class ShapeController : Controller
{
    [Authorize]
    [HttpGet("/secure")]
    public string Secure() => "ok";

    [AllowAnonymous]
    [HttpGet("/boom")]
    public string Boom() => throw new InvalidOperationException("SECRET-INTERNAL-PATH-DO-NOT-LEAK");
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
            var entry = FurionTestPluginCompiler.Compile(directory, "shape-token", ["snippets/**"]);
            var assemblyPath = Path.Combine(directory, entry);
            loadContext = new FurionPluginLoadContext("shape-token", assemblyPath);
            assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
            FurionApplicationParts.Add(app.Services, assembly);

            using var client = new HttpClient();
            using var authorized = await WaitForStatusAsync(client, baseUrl + "/furion/shape-token/secure", HttpStatusCode.Unauthorized, cancellationToken);
            await Assert.That(authorized.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            await Assert.That(authorized.Content.Headers.ContentType?.MediaType).IsEqualTo("application/problem+json");
            await Assert.That(await authorized.Content.ReadAsStringAsync(cancellationToken)).Contains("authentication.not_authenticated");

            using var boom = await client.GetAsync(baseUrl + "/furion/shape-token/boom", cancellationToken);
            var boomBody = await boom.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(boom.StatusCode).IsEqualTo(HttpStatusCode.InternalServerError);
            await Assert.That(boomBody).DoesNotContain("SECRET-INTERNAL");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            loadContext?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 轮询等待端点返回期望状态码
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">端点地址</param>
    /// <param name="expected">期望状态码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>命中期望状态码的响应</returns>
    /// <exception cref="InvalidOperationException">端点未返回期望状态码时抛出</exception>
    private static async Task<HttpResponseMessage> WaitForStatusAsync(HttpClient client, string url, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        for (var i = 0; i < 50; i++)
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == expected)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var content = new StringContent(body);
                content.Headers.ContentType = response.Content.Headers.ContentType;
                return new HttpResponseMessage(response.StatusCode) { Content = content };
            }
            await Task.Delay(100, cancellationToken);
        }
        throw new InvalidOperationException($"Endpoint {url} never returned {expected}.");
    }
}
