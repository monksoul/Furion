// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Furion.Web.Endpoints;

/// <summary>
/// 统一插件端点的授权规则
/// </summary>
/// <remarks>
/// 无授权标注不加授权要求，是否匿名由宿主后备策略决定。
/// 只标裸授权特性时补 <c>FurionBearer</c> 认证方案并归一为 <c>Furion</c> 策略。
/// 策略内的守门与租户一致性校验随之生效。
/// </remarks>
internal static class FurionPluginEndpointAuthorization
{
    /// <summary>
    /// 统一插件端点授权并派生所需权限
    /// </summary>
    /// <remarks>
    /// 显式匿名一律优先，权限声明被忽略。
    /// 类型声明权限返回完整码，仅方法声明权限返回空但仍要求登录。
    /// 声明权限或 hub 方法带权限且缺 Furion 策略时补一条，不改插件特性。
    /// </remarks>
    /// <param name="metadata">端点元数据，可能被就地补充授权元数据</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>类型声明的完整权限码与是否匿名开放</returns>
    /// <exception cref="ArgumentNullException">端点元数据或归属插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">归属插件标识为空或只含空白时抛出</exception>
    public static (string? Permission, bool Anonymous) Normalize(IList<object> metadata, string pluginId)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);

        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            return (null, true);
        }

        FurionAuthorizeMetadata.BindBareAuthorize(metadata);

        var hubType = metadata.OfType<HubMetadata>().FirstOrDefault()?.HubType;
        var permission = ResolvePermission(metadata, pluginId);
        var requiresFurionPolicy = permission is not null || (hubType is not null && HasMethodPermission(hubType));

        if (requiresFurionPolicy
            && metadata.OfType<AuthorizeAttribute>().Any(static authorize => string.Equals(authorize.Policy, FurionDefaults.FurionPolicyName, StringComparison.Ordinal)) is false)
        {
            metadata.Add(new AuthorizeAttribute { Policy = FurionDefaults.FurionPolicyName });
        }

        return (permission, false);
    }

    /// <summary>
    /// 按端点元数据派生完整权限码
    /// </summary>
    /// <param name="metadata">端点元数据</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>完整权限码，未声明时为空</returns>
    private static string? ResolvePermission(IList<object> metadata, string pluginId)
    {
        var permission = metadata.OfType<FurionPermissionAttribute>().FirstOrDefault()?.Permission;
        return string.IsNullOrWhiteSpace(permission) ? null : FurionPluginNamespaces.Prefix(pluginId, permission);
    }

    /// <summary>
    /// 判断 hub 类型的方法是否声明权限
    /// </summary>
    /// <param name="hubType">hub 类型</param>
    /// <returns>有方法声明权限返回真</returns>
    private static bool HasMethodPermission(Type hubType) =>
        hubType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Any(static method => method.GetCustomAttributes(inherit: true).OfType<FurionPermissionAttribute>().Any());
}
