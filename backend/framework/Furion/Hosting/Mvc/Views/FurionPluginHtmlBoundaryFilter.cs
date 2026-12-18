// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Furion.Web.Frontend;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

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
    /// <remarks>
    /// 插件视图响应写入安全响应头。
    /// </remarks>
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
        var prefix = CombinePrefix(pathBase, metadata.ScopeRootBody());
        var rewritten = FurionPluginHtmlBoundaryRewriter.Rewrite(html, metadata.RoutePrefix, prefix, pathBase);
        var bytes = Encoding.UTF8.GetBytes(rewritten);
        FurionFrontendSecurityHeaders.Apply(httpContext.Response);
        httpContext.Response.ContentLength = bytes.Length;
        await originalBody.WriteAsync(bytes, httpContext.RequestAborted);
    }

    /// <summary>
    /// 拼接请求基址与插件作用域前缀
    /// </summary>
    /// <remarks>
    /// 根槽作用域前缀为空，拼接结果不带尾随斜杠。
    /// </remarks>
    /// <param name="pathBase">请求基址</param>
    /// <param name="scopeRootBody">插件作用域前缀，根槽为空</param>
    /// <returns>无重复斜杠的前缀</returns>
    internal static string CombinePrefix(string pathBase, string scopeRootBody)
    {
        var basePart = pathBase.TrimEnd('/');
        var bodyPart = scopeRootBody.Trim('/');
        return bodyPart.Length == 0 ? basePart : basePart + "/" + bodyPart;
    }
}
