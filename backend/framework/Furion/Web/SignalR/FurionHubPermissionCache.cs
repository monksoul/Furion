// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Furion.Web.SignalR;

/// <summary>
/// 插件 hub 方法所需权限的解析缓存
/// </summary>
/// <remarks>
/// 可以并发调用。
/// </remarks>
/// <param name="pluginId">归属插件标识</param>
internal sealed class FurionHubPermissionCache(string pluginId)
{
    /// <summary>
    /// 无权限标记
    /// </summary>
    private const string NoPermission = "";

    /// <summary>
    /// 已解析的所需权限
    /// </summary>
    private readonly ConcurrentDictionary<(Type HubType, MethodInfo Method), string> _resolved = new();

    /// <summary>
    /// 已缓存的方法数
    /// </summary>
    internal int Count => _resolved.Count;

    /// <summary>
    /// 解析 hub 方法权限码，读缓存
    /// </summary>
    /// <remarks>
    /// 方法级声明覆盖 hub 类型级声明。
    /// 方法或 hub 类型声明了匿名放行，或两者都没有权限声明时返回空，表示放行。
    /// </remarks>
    /// <param name="hubType">hub 类型</param>
    /// <param name="method">被调方法</param>
    /// <returns>完整权限码，无需校验时为空</returns>
    /// <exception cref="ArgumentNullException">hub 类型或被调方法为空时抛出</exception>
    internal string? Resolve(Type hubType, MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(hubType);
        ArgumentNullException.ThrowIfNull(method);
        var permission = _resolved.GetOrAdd(
            (hubType, method),
            static (key, state) => ResolveUncached(key.HubType, key.Method, state) ?? NoPermission,
            pluginId);
        return permission.Length == 0 ? null : permission;
    }

    /// <summary>
    /// 解析 hub 方法权限码，不读缓存
    /// </summary>
    /// <param name="hubType">hub 类型</param>
    /// <param name="method">被调方法</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>完整权限码，无需校验时为空</returns>
    internal static string? ResolveUncached(Type hubType, MethodInfo method, string pluginId)
    {
        if (HasAllowAnonymous(hubType) || HasAllowAnonymous(method))
        {
            return null;
        }

        var methodPermission = PermissionOf(method);
        if (!string.IsNullOrWhiteSpace(methodPermission))
        {
            return FurionPluginCodeQualifier.Qualify(pluginId, methodPermission);
        }

        var hubPermission = PermissionOf(hubType);
        return string.IsNullOrWhiteSpace(hubPermission) ? null : FurionPluginCodeQualifier.Qualify(pluginId, hubPermission);
    }

    /// <summary>
    /// 判断成员是否声明匿名放行
    /// </summary>
    /// <param name="member">hub 类型或被调方法</param>
    /// <returns>声明了匿名放行返回真</returns>
    private static bool HasAllowAnonymous(MemberInfo member) =>
        member.GetCustomAttributes(inherit: true).OfType<IAllowAnonymous>().Any();

    /// <summary>
    /// 读取成员声明的权限短码
    /// </summary>
    /// <param name="member">hub 类型或被调方法</param>
    /// <returns>权限短码，未声明时为空</returns>
    private static string? PermissionOf(MemberInfo member) =>
        member.GetCustomAttributes(inherit: true).OfType<FurionPermissionAttribute>().FirstOrDefault()?.Permission;
}
