// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Furion.Web.Authentication;

/// <summary>
/// 插件权限声明解析器
/// </summary>
internal static class FurionPermissionResolver
{
    /// <summary>
    /// 按特性集合解析完整权限标识
    /// </summary>
    /// <remarks>
    /// 插件只写业务短码，完整权限码按归属插件标识拼接。
    /// </remarks>
    /// <param name="attributes">类型或方法的特性</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>所需完整权限标识，无声明时为空</returns>
    internal static string? Resolve(IEnumerable<object> attributes, string pluginId)
    {
        var permission = attributes.OfType<FurionPermissionAttribute>().FirstOrDefault()?.Permission;
        return string.IsNullOrWhiteSpace(permission) ? null : FurionPluginCodeQualifier.Qualify(pluginId, permission);
    }

    /// <summary>
    /// 按控制器与动作解析完整权限标识
    /// </summary>
    /// <remarks>
    /// 动作级声明覆盖类级声明，均无声明时返回空。
    /// </remarks>
    /// <param name="controller">控制器模型</param>
    /// <param name="action">动作模型</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>所需完整权限标识，无声明时为空</returns>
    internal static string? Resolve(ControllerModel controller, ActionModel action, string pluginId) =>
        Resolve(action.Attributes, pluginId) ?? Resolve(controller.Attributes, pluginId);
}
