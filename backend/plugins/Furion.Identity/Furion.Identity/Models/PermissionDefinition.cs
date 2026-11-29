// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Models;

/// <summary>
/// 权限目录项
/// </summary>
/// <param name="Permission">完整权限标识</param>
/// <param name="DisplayName">给人看的名称</param>
/// <param name="Description">更详细的说明，可为空</param>
/// <param name="Group">分组键，界面按它归类</param>
internal sealed record PermissionDefinition(string Permission, string DisplayName, string? Description, string Group);
