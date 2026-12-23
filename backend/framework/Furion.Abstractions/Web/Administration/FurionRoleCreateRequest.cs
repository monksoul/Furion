// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Administration;

/// <summary>
/// 创建角色请求
/// </summary>
/// <param name="Name">角色名</param>
/// <param name="Description">说明，没有时为空</param>
public sealed record FurionRoleCreateRequest(string Name, string? Description);
