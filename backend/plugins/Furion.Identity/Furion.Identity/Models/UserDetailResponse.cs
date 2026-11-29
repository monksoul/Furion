// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Models;

/// <summary>
/// 用户详情响应
/// </summary>
/// <param name="Id">用户标识</param>
/// <param name="Username">登录用户名</param>
/// <param name="DisplayName">显示名</param>
/// <param name="Email">邮箱，可为空</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Roles">用户拥有的角色关联行</param>
internal sealed record UserDetailResponse(int Id, string Username, string DisplayName, string? Email, bool IsEnabled, FurionUserRoleRow[] Roles);
