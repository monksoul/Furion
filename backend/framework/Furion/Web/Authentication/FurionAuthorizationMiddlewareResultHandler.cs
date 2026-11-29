// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Furion.Web.Authentication;

/// <summary>
/// 把插件端点的授权拒绝写成统一问题信封
/// </summary>
/// <remarks>
/// 只改写插件端点与大脑认证入口的拒绝，其余交给宿主处理器或框架默认实现。
/// 未认证的请求不改写，成功结果直接放行。
/// 拒绝固定回 403 与 authentication.forbidden，不暴露缺哪个权限。
/// </remarks>
internal sealed class FurionAuthorizationMiddlewareResultHandler : IAuthorizationMiddlewareResultHandler
{
    /// <summary>
    /// 宿主或框架默认的授权拒绝处理器
    /// </summary>
    private readonly IAuthorizationMiddlewareResultHandler _inner;

    /// <summary>
    /// 大脑认证入口的路径前缀
    /// </summary>
    private readonly PathString _authenticationPath;

    /// <summary>
    /// 初始化授权拒绝处理器
    /// </summary>
    public FurionAuthorizationMiddlewareResultHandler()
        : this(null, null)
    {
    }

    /// <summary>
    /// 初始化授权拒绝处理器并包裹宿主已有实现
    /// </summary>
    /// <param name="inner">宿主已有的授权拒绝处理器，空时使用框架默认实现</param>
    /// <param name="options">大脑配置，默认空表示用默认路由前缀</param>
    public FurionAuthorizationMiddlewareResultHandler(IAuthorizationMiddlewareResultHandler? inner, FurionOptions? options = null)
    {
        _inner = inner ?? new AuthorizationMiddlewareResultHandler();
        _authenticationPath = new PathString(FurionDefaults.AuthenticationPath(options?.RoutePrefix ?? FurionDefaults.RoutePrefix));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">授权上下文为空时抛出</exception>
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (authorizeResult.Succeeded)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        if (authorizeResult.Forbidden
            && context.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { } metadata)
        {
            await FurionProblemResponse.WriteAsync(
                context,
                StatusCodes.Status403Forbidden,
                FurionAuthenticationErrorCodes.Forbidden,
                "Forbidden",
                "The authenticated caller does not hold the permission required by this endpoint.",
                metadata.PluginId,
                context.Request.Path,
                cancellationToken: context.RequestAborted).ConfigureAwait(false);
            return;
        }

        if (authorizeResult.Forbidden && context.Request.Path.StartsWithSegments(_authenticationPath))
        {
            await FurionProblemResponse.WriteAsync(
                context,
                StatusCodes.Status403Forbidden,
                FurionAuthenticationErrorCodes.Forbidden,
                "Forbidden",
                "The authenticated caller does not hold the permission required by this endpoint.",
                null,
                context.Request.Path,
                cancellationToken: context.RequestAborted).ConfigureAwait(false);
            return;
        }

        await _inner.HandleAsync(next, context, policy, authorizeResult).ConfigureAwait(false);
    }
}
