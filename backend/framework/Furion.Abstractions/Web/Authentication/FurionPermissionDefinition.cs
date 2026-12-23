// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 一条权限声明
/// </summary>
/// <remarks>
/// 完整权限码由归属插件标识与插件内短码拼成。
/// 声明没有给名称时按短码生成可读名称。
/// </remarks>
/// <param name="Code">完整权限码</param>
/// <param name="PluginId">归属插件标识</param>
/// <param name="ShortCode">插件内短码</param>
/// <param name="DisplayName">可读名称</param>
/// <param name="Description">说明，没有时为空</param>
public sealed record FurionPermissionDefinition(string Code, string PluginId, string ShortCode, string DisplayName, string? Description);
