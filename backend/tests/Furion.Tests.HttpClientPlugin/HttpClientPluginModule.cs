// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Tests.HttpClientPlugin;

/// <summary>
/// 注册插件 HTTP 客户端工厂并映射测试端点
/// </summary>
public sealed class HttpClientPluginModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddHttpClient();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("/call", CallAsync);
    }

    /// <summary>
    /// 调用查询参数中的 HTTP 地址
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task CallAsync(HttpContext context)
    {
        var target = context.Request.Query["url"].ToString();
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("url", context.RequestAborted);
            return;
        }

        var factory = context.RequestServices.GetRequiredService<IHttpClientFactory>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(uri, context.RequestAborted);
        context.Response.StatusCode = (int)response.StatusCode;
        await context.Response.WriteAsync(await response.Content.ReadAsStringAsync(context.RequestAborted), context.RequestAborted);
    }
}
