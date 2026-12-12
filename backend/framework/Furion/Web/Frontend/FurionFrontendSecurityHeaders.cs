// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Net.Http.Headers;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端静态资源的安全响应头
/// </summary>
/// <remarks>
/// 插件前缀静态资源与根槽静态资源使用同一组响应头。
/// 同源页面可嵌入前端界面，跨站嵌入被拒绝。
/// </remarks>
internal static class FurionFrontendSecurityHeaders
{
    /// <summary>
    /// 来源策略响应头名
    /// </summary>
    private const string ReferrerPolicyHeader = "Referrer-Policy";

    /// <summary>
    /// 权限策略响应头名
    /// </summary>
    private const string PermissionsPolicyHeader = "Permissions-Policy";

    /// <summary>
    /// 写入安全响应头
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <exception cref="ArgumentNullException">响应为空时抛出</exception>
    public static void Apply(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        response.Headers[HeaderNames.XFrameOptions] = "SAMEORIGIN";
        response.Headers[ReferrerPolicyHeader] = "no-referrer";
        response.Headers[PermissionsPolicyHeader] = "camera=(), microphone=(), geolocation=()";
    }
}
