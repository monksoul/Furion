// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 全量替换角色权限请求
/// </summary>
/// <remarks>
/// 必须提交完整清单，未列出的权限会被移除。
/// </remarks>
/// <param name="Permissions">权限标识清单，最多 256 项，为空时清空全部权限</param>
public sealed record SetRolePermissionsRequest([MaxLength(256)] string[]? Permissions);
