// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Http.Timeouts;

namespace Furion.Web.Pipeline;

/// <summary>
/// 原生请求限时策略工厂
/// </summary>
internal static class FurionRequestTimeoutPolicies
{
    /// <summary>
    /// 创建 504 问题详情策略
    /// </summary>
    /// <param name="pluginId">归属插件标识，为空时取端点归属或大脑</param>
    /// <param name="timeout">限时时长</param>
    /// <returns>原生请求限时策略</returns>
    public static RequestTimeoutPolicy Create(string? pluginId, TimeSpan timeout) => new()
    {
        Timeout = timeout,
        TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
        WriteTimeoutResponse = async httpContext =>
        {
            if (httpContext.Response.HasStarted)
            {
                httpContext.Items[FurionTimeoutCoordination.NativeTimeoutResponseItemKey] = true;
                return;
            }

            httpContext.Items[FurionTimeoutCoordination.NativeTimeoutResponseItemKey] = true;
            var effectivePluginId = pluginId
                ?? httpContext.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId
                ?? FurionDefaults.BrainId;
            await FurionProblemResponse.WriteAsync(
                httpContext,
                StatusCodes.Status504GatewayTimeout,
                FurionDefaults.WatchdogTimeoutCode,
                "Gateway Timeout",
                "Plugin handler timed out.",
                effectivePluginId,
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }
    };
}
