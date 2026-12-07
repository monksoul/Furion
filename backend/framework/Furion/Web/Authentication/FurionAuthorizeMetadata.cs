// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authorization;

namespace Furion.Web.Authentication;

/// <summary>
/// 插件端点的授权元数据归一
/// </summary>
/// <remarks>
/// 控制器端点与最小 API 端点都适用。
/// </remarks>
internal static class FurionAuthorizeMetadata
{
    /// <summary>
    /// 为裸授权特性补认证方案与授权策略
    /// </summary>
    /// <remarks>
    /// 只处理策略、角色与方案三项都为空的特性，作者显式写过任一项时保持原样。
    /// 命中的特性补 <c>FurionBearer</c> 方案名与 <c>Furion</c> 策略名。
    /// 插件端点的守门与租户一致性校验随之生效。
    /// </remarks>
    /// <param name="metadata">授权特性集合</param>
    public static void BindBareAuthorize(IEnumerable<object> metadata)
    {
        foreach (var authorize in metadata.OfType<AuthorizeAttribute>())
        {
            if (authorize.Policy is not null || authorize.Roles is not null ||
                !string.IsNullOrEmpty(authorize.AuthenticationSchemes))
            {
                continue;
            }

            authorize.AuthenticationSchemes = FurionDefaults.BearerAuthenticationScheme;
            authorize.Policy = FurionDefaults.FurionPolicyName;
        }
    }
}
