// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;

namespace Furion.Web.Authentication;

/// <summary>
/// 判断请求是否满足 Furion 授权要求
/// </summary>
/// <remarks>
/// 已登录用户的令牌域须被端点接受，权限交由令牌所属域的权威判定。
/// 请求带租户时令牌租户须一致。
/// 插件调用方只能访问声明互调且没有权限要求的插件端点，端点声明名单时须在名单内。
/// 大脑自身的端点按声明的接受域判定。
/// </remarks>
internal sealed class FurionAuthorizationHandler : AuthorizationHandler<FurionAuthorizationRequirement>
{
    /// <summary>
    /// 域不匹配的审计原因短码
    /// </summary>
    private const string RealmDeniedReason = "realm";

    /// <summary>
    /// 权限不足的审计原因短码
    /// </summary>
    private const string PermissionDeniedReason = "permission";

    /// <summary>
    /// HTTP 上下文访问器
    /// </summary>
    private readonly IHttpContextAccessor _accessor;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionAuthorizationHandler> _logger;

    /// <summary>
    /// 构造授权处理器
    /// </summary>
    /// <param name="accessor">HTTP 上下文访问器</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文访问器或日志记录器为空时抛出</exception>
    public FurionAuthorizationHandler(IHttpContextAccessor accessor, ILogger<FurionAuthorizationHandler> logger)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        ArgumentNullException.ThrowIfNull(logger);
        _accessor = accessor;
        _logger = logger;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, FurionAuthorizationRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        var http = _accessor.HttpContext;

        if (context.User.Identity?.IsAuthenticated == true)
        {
            var endpoint = http?.GetEndpoint();
            var metadata = endpoint?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
            var hostRealm = FurionAuthenticationRealms.ResolveHostRealm(http?.RequestServices);
            var realm = FurionAuthenticationRealms.ResolveRealm(context.User, hostRealm);
            var accepted = FurionAuthenticationRealms.ResolveAccepted(endpoint?.Metadata ?? [], metadata?.PluginId, hostRealm);
            if (!FurionAuthenticationRealms.Accepts(accepted, realm))
            {
                FurionSecurityAudit.Denied(RealmDeniedReason, metadata?.PluginId, "realm " + realm, _logger);
                context.Fail();
                return;
            }

            if (metadata is { Permission: { Length: > 0 } permission })
            {
                var binding = FurionAuthenticationRealms.ResolveGate(http, realm, hostRealm);
                if (binding is null || http is null)
                {
                    FurionSecurityAudit.Denied(PermissionDeniedReason, metadata.PluginId, "authentication gate is missing", _logger);
                    context.Fail();
                    return;
                }

                var call = FurionPluginBoundaryCall.Create(http.RequestServices, http, binding.PluginId, _logger, FurionDefaults.WatchdogInvocationPhase);
                var (outcome, allowed) = await FurionPluginWatchdog.GuardResultAsync(
                    cancellationToken => binding.Gate.CheckPermissionAsync(context.User, permission, cancellationToken),
                    call).ConfigureAwait(false);
                if (!outcome.Succeeded || !allowed)
                {
                    FurionSecurityAudit.Denied(PermissionDeniedReason, metadata.PluginId, "permission " + permission, _logger);
                    context.Fail();
                    return;
                }
            }

            var requestTenant = http?.RequestServices?.GetService<IFurionTenant>()?.TenantId;
            var claimedTenant = context.User.FindFirst(FurionDefaults.TenantClaimType)?.Value;
            if (!string.IsNullOrEmpty(requestTenant)
                && !string.Equals(requestTenant, claimedTenant, StringComparison.Ordinal))
            {
                FurionSecurityAudit.Denied(FurionSecurityAudit.TenantDeniedReason, metadata?.PluginId, "token tenant does not match the request tenant", _logger);
                context.Fail();
                return;
            }

            context.Succeed(requirement);
            return;
        }

        var caller = http?.Features.Get<IFurionPluginCallerFeature>();
        var endpointMetadata = http?.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
        if (caller is not null)
        {
            var allowedCaller = endpointMetadata is { RequiresPluginCaller: true }
                && string.IsNullOrEmpty(endpointMetadata.Permission)
                && (endpointMetadata.InteropCallers is not { Count: > 0 } allowed
                    || allowed.Contains(caller.CallerPluginId, StringComparer.Ordinal));
            if (!allowedCaller)
            {
                FurionSecurityAudit.Denied("interop", endpointMetadata?.PluginId, $"caller={caller.CallerPluginId}", _logger);
                context.Fail();
                return;
            }

            context.Succeed(requirement);
        }
    }
}
