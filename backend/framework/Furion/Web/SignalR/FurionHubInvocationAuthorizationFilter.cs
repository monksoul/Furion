// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;

namespace Furion.Web.SignalR;

/// <summary>
/// 校验 hub 调用权限的过滤器
/// </summary>
/// <remarks>
/// 方法或 hub 声明权限时，要求已登录并通过认证守门校验。
/// 开启 <c>Furion:Security:RequirePluginAuthorization</c> 后，未声明权限的方法也要求登录。
/// 权限失败或调用超时只让本次调用失败，连接不断开。
/// </remarks>
/// <param name="pluginId">归属插件标识</param>
/// <param name="invocationTimeout">插件调用限时，取宿主配置</param>
/// <param name="requireAuthorization">是否要求未声明权限的 hub 调用已登录，默认否</param>
internal sealed class FurionHubInvocationAuthorizationFilter(string pluginId, TimeSpan invocationTimeout, bool requireAuthorization = false) : IHubFilter
{
    /// <summary>
    /// 所需权限解析缓存
    /// </summary>
    private readonly FurionHubPermissionCache _permissions = new(pluginId);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">hub 调用上下文或后续调用链为空时抛出</exception>
    /// <exception cref="HubException">租户不一致、权限不足或调用超时时抛出</exception>
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        ArgumentNullException.ThrowIfNull(invocationContext);
        ArgumentNullException.ThrowIfNull(next);
        VerifyTenant(invocationContext.Context.User, invocationContext.ServiceProvider.GetService<IFurionTenant>()?.TenantId);
        var permission = ResolvePermission(invocationContext);
        if (permission is not null)
        {
            await CheckPermissionAsync(invocationContext, permission).ConfigureAwait(false);
        }
        else if (requireAuthorization && invocationContext.Context.User?.Identity?.IsAuthenticated != true)
        {
            throw new HubException("Authentication is required to invoke this hub method.");
        }

        return await InvokeWithinTimeoutAsync(invocationContext, next).ConfigureAwait(false);
    }

    /// <summary>
    /// 校验令牌租户与当前请求租户一致
    /// </summary>
    /// <remarks>
    /// 只对已认证主体比对，请求不在租户作用域时不做比对。
    /// 不一致时只失败本次 hub 调用，连接保留。
    /// </remarks>
    /// <param name="principal">当前用户</param>
    /// <param name="requestTenant">当前请求租户标识</param>
    /// <exception cref="HubException">令牌租户与请求租户不一致时抛出</exception>
    internal static void VerifyTenant(ClaimsPrincipal? principal, string? requestTenant)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var claimedTenant = principal.FindFirst(FurionDefaults.TenantClaimType)?.Value;
        if (!string.IsNullOrEmpty(requestTenant)
            && !string.Equals(requestTenant, claimedTenant, StringComparison.Ordinal))
        {
            throw new HubException("The token tenant does not match the request tenant.");
        }
    }

    /// <summary>
    /// 校验本次调用所需的插件权限
    /// </summary>
    /// <remarks>
    /// 守门判定受看门狗限时约束，未通过只让本次调用失败。
    /// </remarks>
    /// <param name="invocationContext">hub 调用上下文</param>
    /// <param name="permission">所需完整权限码</param>
    /// <exception cref="HubException">未认证、无权限或守门判定超时时抛出</exception>
    private async Task CheckPermissionAsync(HubInvocationContext invocationContext, string permission)
    {
        var services = invocationContext.ServiceProvider;
        var principal = invocationContext.Context.User;
        var gate = services.GetService<IFurionAuthenticationGate>();
        if (gate is null || principal?.Identity?.IsAuthenticated != true)
        {
            throw Denied(invocationContext, permission);
        }

        var httpContext = invocationContext.Context.GetHttpContext();
        var call = FurionPluginBoundaryCall.Create(services, httpContext, pluginId, ResolveLogger(services), FurionDefaults.WatchdogInvocationPhase);
        var (outcome, allowed) = await FurionPluginWatchdog.GuardResultAsync(
            cancellationToken => gate.CheckPermissionAsync(principal, permission, cancellationToken),
            call).ConfigureAwait(false);
        if (!outcome.Succeeded || !allowed)
        {
            throw Denied(invocationContext, permission);
        }
    }

    /// <summary>
    /// 在插件调用限时内执行 hub 方法体
    /// </summary>
    /// <remarks>
    /// 限时取宿主大脑配置，插件不可覆盖。
    /// 超时只让本次调用失败。
    /// </remarks>
    /// <param name="invocationContext">hub 调用上下文</param>
    /// <param name="next">后续调用链</param>
    /// <returns>hub 方法返回值</returns>
    /// <exception cref="HubException">插件方法体超过宿主配置的插件调用限时时抛出</exception>
    private async ValueTask<object?> InvokeWithinTimeoutAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var services = invocationContext.ServiceProvider;
        var call = FurionPluginBoundaryCall.Create(
            services,
            invocationContext.Context.GetHttpContext(),
            pluginId,
            ResolveLogger(services),
            FurionDefaults.WatchdogHubPhase) with
        { Timeout = invocationTimeout };
        try
        {
            return await FurionPluginWatchdog.RunHubInvocationAsync(() => next(invocationContext).AsTask(), call).ConfigureAwait(false);
        }
        catch (FurionPluginOperationException exception) when (exception.Code == FurionDefaults.WatchdogTimeoutCode)
        {
            throw new HubException(
                $"Failed to invoke '{invocationContext.HubMethodName}' because plugin '{pluginId}' exceeded the {invocationTimeout.TotalSeconds:0.##}s invocation timeout.",
                exception);
        }
    }

    /// <summary>
    /// 解析插件容器内的日志记录器
    /// </summary>
    /// <param name="services">本次调用的服务提供者</param>
    /// <returns>日志记录器，插件容器未提供时用空实现</returns>
    private static ILogger ResolveLogger(IServiceProvider services) =>
        services.GetService<ILogger<FurionHubInvocationAuthorizationFilter>>() ?? NullLogger<FurionHubInvocationAuthorizationFilter>.Instance;

    /// <summary>
    /// 读取被调方法所需的完整权限码
    /// </summary>
    /// <param name="invocationContext">hub 调用上下文</param>
    /// <returns>完整权限码，无需校验时为空</returns>
    private string? ResolvePermission(HubInvocationContext invocationContext)
    {
        if (invocationContext.Hub is not { } hub || invocationContext.HubMethod is not { } method)
        {
            return null;
        }

        return _permissions.Resolve(hub.GetType(), method);
    }

    /// <summary>
    /// 构造只让本次调用失败的可诊断错误
    /// </summary>
    /// <param name="invocationContext">hub 调用上下文</param>
    /// <param name="permission">所需完整权限码</param>
    /// <returns>hub 异常，只让本次调用失败</returns>
    private static HubException Denied(HubInvocationContext invocationContext, string permission) =>
        new($"Failed to invoke '{invocationContext.HubMethodName}' because user is unauthorized for permission '{permission}'.");
}
