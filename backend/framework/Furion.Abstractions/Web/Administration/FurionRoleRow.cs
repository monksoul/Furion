// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Administration;

/// <summary>
/// 角色行
/// </summary>
/// <param name="Id">角色标识</param>
/// <param name="Name">角色名</param>
/// <param name="Description">说明，没有时为空</param>
/// <param name="UserCount">成员数</param>
/// <param name="PermissionCount">已授予权限数</param>
/// <param name="CreatedAtUtc">创建时间</param>
/// <param name="IsProtected">提供方判定不可删除、不可改名与不可改权限时为真</param>
public sealed record FurionRoleRow(string Id, string Name, string? Description, int UserCount, int PermissionCount, DateTimeOffset CreatedAtUtc, bool IsProtected);
