// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Furion.Web.Pipeline;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 插件视图 HTML 出站地址拼接过滤器
/// </summary>
/// <remarks>
/// 把插件视图里的链接地址补上插件公开前缀。
/// 非视图结果与非插件请求原样放行。
/// </remarks>
internal sealed class FurionPluginHtmlBoundaryFilter : IAsyncResultFilter
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">结果上下文或执行委托为空时抛出</exception>
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var httpContext = context.HttpContext;
        var metadata = httpContext.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
        if (metadata is null || string.IsNullOrEmpty(metadata.PluginId) || context.Result is not (ViewResult or PartialViewResult))
        {
            await next();
            return;
        }

        var originalBody = httpContext.Response.Body;
        using var buffer = new MemoryStream();
        httpContext.Response.Body = buffer;
        try
        {
            await next();
        }
        finally
        {
            httpContext.Response.Body = originalBody;
        }

        buffer.Position = 0;
        using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var html = await reader.ReadToEndAsync(httpContext.RequestAborted);
        var pathBase = httpContext.Request.PathBase.Value ?? string.Empty;
        var prefix = pathBase + "/" + metadata.ScopeRootBody();
        var rewritten = FurionPluginHtmlBoundaryRewriter.Rewrite(html, metadata.RoutePrefix, prefix, pathBase);
        var bytes = Encoding.UTF8.GetBytes(rewritten);
        httpContext.Response.ContentLength = bytes.Length;
        await originalBody.WriteAsync(bytes, httpContext.RequestAborted);
    }
}
