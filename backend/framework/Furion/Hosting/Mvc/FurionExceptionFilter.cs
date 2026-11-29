// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 业务异常响应过滤器
/// </summary>
/// <remarks>
/// 捕获 <see cref="FurionException" />，按异常类型写回 400、403 或 409。
/// 响应体为 problem+json，<c>details</c> 列出被拒绝的字段名。
/// 其余异常放行，按默认 500 处理。
/// </remarks>
internal sealed class FurionExceptionFilter : IAsyncExceptionFilter
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public Task OnExceptionAsync(ExceptionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Exception is not FurionException exception)
        {
            return Task.CompletedTask;
        }

        var status = FurionProblemResponse.ResolveStatusCode(exception);
        var details = FurionProblemResponse.ResolveDetails(exception);
        var pluginId = exception.SourcePluginId
            ?? context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId;
        var code = FurionErrorCodes.Resolve(pluginId, exception);

        var problem = FurionProblemResponse.Create(
            status,
            code,
            FurionProblemResponse.ReasonPhrase(status),
            exception.Message,
            pluginId,
            context.HttpContext.Request.Path,
            context.HttpContext.TraceIdentifier,
            details);

        if (context.HttpContext.RequestServices?.GetService<IOptions<ProblemDetailsOptions>>()?.Value.CustomizeProblemDetails is { } customize)
        {
            customize(new ProblemDetailsContext { HttpContext = context.HttpContext, ProblemDetails = problem });
        }

        var result = new ObjectResult(problem)
        {
            StatusCode = status
        };
        result.ContentTypes.Add("application/problem+json");
        context.Result = result;
        context.ExceptionHandled = true;
        return Task.CompletedTask;
    }
}
