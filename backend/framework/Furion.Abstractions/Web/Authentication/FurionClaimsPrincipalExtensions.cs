// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Claims;

namespace Furion.Web.Authentication;

/// <summary>
/// 用户显示名读取扩展
/// </summary>
/// <remarks>
/// 未认证或声明缺失时返回空，不抛异常。
/// </remarks>
public static class FurionClaimsPrincipalExtensions
{
    /// <summary>
    /// 取当前用户显示名
    /// </summary>
    /// <remarks>
    /// 显示名取自 <see cref="FurionDefaults.DisplayNameClaimType" /> 声明，缺失时用 <see cref="ClaimTypes.Name" />。
    /// 未认证或两者都缺失时返回空。
    /// </remarks>
    /// <param name="principal">当前用户主体，可为空</param>
    /// <returns>显示名，缺失时为空</returns>
    public static string? GetDisplayName(this ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return principal.FindFirst(FurionDefaults.DisplayNameClaimType)?.Value
            ?? principal.FindFirst(ClaimTypes.Name)?.Value;
    }
}
