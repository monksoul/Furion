// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;

namespace Furion.Identity.Models;

/// <summary>
/// 创建角色请求
/// </summary>
/// <param name="Name">角色名，最长 64 个字符</param>
/// <param name="Description">描述，可为空，最长 512 个字符</param>
public sealed record CreateRoleRequest(
    [Required]
    [StringLength(64)]
    string Name,

    [StringLength(512)]
    string? Description);
