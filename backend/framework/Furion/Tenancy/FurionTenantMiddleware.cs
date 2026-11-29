// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;

namespace Furion.Tenancy;

/// <summary>
/// 每个请求进入时解析一次租户
/// </summary>
/// <remarks>
/// 解析成功后成为当前租户并写入请求特性，没有租户时直接放行。
/// 租户标识不合法时返回 400 和 <c>tenant.invalid</c>。
/// 解析器不可用、解析超时或解析出错时返回 503。
/// </remarks>
/// <param name="next">请求管道的下一环</param>
/// <param name="tenant">租户上下文</param>
/// <param name="logger">日志记录器</param>
internal sealed class FurionTenantMiddleware(RequestDelegate next, IFurionTenant tenant, ILogger<FurionTenantMiddleware> logger)
{
    /// <summary>
    /// 解析租户并继续处理请求
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var resolver = context.RequestServices.GetService<IFurionTenantResolver>();
        if (resolver is null)
        {
            logger.LogError("Tenant resolution for {Method} {Path} was unavailable and the request was rejected.", context.Request.Method, context.Request.Path.Value);
            await WriteRejectionAsync(context, StatusCodes.Status503ServiceUnavailable, FurionDefaults.TenantUnavailableCode, "The tenant resolver is unavailable.");
            return;
        }

        FurionTenantIdentity? resolved;
        var callerTenantId = context.Features.Get<IFurionPluginCallerFeature>()?.TenantId;
        if (!string.IsNullOrWhiteSpace(callerTenantId))
        {
            try
            {
                resolved = new FurionTenantIdentity(callerTenantId);
            }
            catch (FurionTenantException rejection)
            {
                logger.LogWarning(rejection, "The tenant carried by the verified plugin caller was rejected for {Method} {Path}.", context.Request.Method, context.Request.Path.Value);
                await WriteRejectionAsync(context, StatusCodes.Status400BadRequest, rejection.Code);
                return;
            }
        }
        else
        {
            var furionPrincipal = await AuthenticateBearerAsync(context).ConfigureAwait(false);
            var originalUser = context.User;
            if (furionPrincipal is not null)
            {
                context.User = furionPrincipal;
            }

            try
            {
                var call = FurionPluginBoundaryCall.Create(context.RequestServices, context, typeof(IFurionTenantResolver), logger, FurionDefaults.WatchdogInvocationPhase);
                var (outcome, resolvedByHost) = await FurionPluginWatchdog.GuardResultAsync<FurionTenantIdentity?>(
                    cancellationToken => resolver.ResolveAsync(new FurionTenantResolveContext(context, context.RequestServices), cancellationToken).AsTask(),
                    call).ConfigureAwait(false);

                if (outcome.Status is FurionPluginGuardStatus.Faulted && outcome.Exception is FurionTenantException rejection)
                {
                    logger.LogWarning(rejection, "Tenant resolution for {Method} {Path} was rejected.", context.Request.Method, context.Request.Path.Value);
                    await WriteRejectionAsync(context, StatusCodes.Status400BadRequest, rejection.Code);
                    return;
                }

                if (!outcome.Succeeded)
                {
                    logger.LogError(outcome.Exception, "Tenant resolution for {Method} {Path} was unavailable and the request was rejected.", context.Request.Method, context.Request.Path.Value);
                    await WriteRejectionAsync(context, StatusCodes.Status503ServiceUnavailable, FurionDefaults.TenantUnavailableCode, "The tenant resolver is unavailable.");
                    return;
                }

                resolved = resolvedByHost;
            }
            finally
            {
                context.User = originalUser;
            }
        }

        if (resolved is null)
        {
            await next(context);
            return;
        }

        context.Features.Set<IFurionTenantFeature>(new FurionTenantFeature(resolved));
        using var scope = tenant is IFurionTenantScope tenantScope ? tenantScope.Change(resolved) : null;
        await next(context);
    }

    /// <summary>
    /// 解析租户前按内置 Bearer 方案认证
    /// </summary>
    /// <remarks>
    /// 只在请求带 <c>Authorization</c> 头且用户未认证时认证一次。
    /// 返回的主体不写入请求用户，调用方用完自行还原。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>认证得到的主体，未认证时为空</returns>
    private static async Task<ClaimsPrincipal?> AuthenticateBearerAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true || string.IsNullOrEmpty(context.Request.Headers.Authorization))
        {
            return null;
        }

        if (context.RequestServices.GetService<IAuthenticationService>() is not { } authentication)
        {
            return null;
        }

        var result = await authentication.AuthenticateAsync(context, FurionDefaults.BearerAuthenticationScheme).ConfigureAwait(false);
        return result.Succeeded ? result.Principal : null;
    }

    /// <summary>
    /// 写入租户拒绝响应
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <param name="code">稳定错误码</param>
    /// <param name="detail">拒绝原因说明，默认表示租户标识不合法</param>
    private static Task WriteRejectionAsync(HttpContext context, int statusCode, string code, string detail = "The tenant identifier is invalid.") =>
        FurionProblemResponse.WriteAsync(
            context,
            statusCode,
            code,
            detail: detail,
            cancellationToken: context.RequestAborted);
}
