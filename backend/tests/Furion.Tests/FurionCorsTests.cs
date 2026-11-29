// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 宿主级 CORS 管道测试
/// </summary>
/// <remarks>
/// 宿主配置原生 CORS 时，预检请求必须在授权之前处理并返回 CORS 头。
/// </remarks>
public sealed class FurionCorsTests
{
    /// <summary>
    /// 验证预检请求先于授权并返回 CORS 头
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Preflight_BeforeAuthorization_ReturnsCorsHeaders(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.Services.AddCors(options => options.AddPolicy("plugin", policy => policy
            .WithOrigins("https://client.example")
            .AllowAnyHeader()
            .AllowAnyMethod()));
        builder.AddFurion();
        using var app = builder.Build();
        app.MapGet("/cors-probe", static () => "ok").RequireCors("plugin").RequireAuthorization();
        app.UseFurion();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Options, app.Urls.First() + "/cors-probe");
            request.Headers.Add("Origin", "https://client.example");
            request.Headers.Add("Access-Control-Request-Method", "GET");

            using var response = await client.SendAsync(request, cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
            await Assert.That(response.Headers.GetValues("Access-Control-Allow-Origin").Single()).IsEqualTo("https://client.example");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }
}
