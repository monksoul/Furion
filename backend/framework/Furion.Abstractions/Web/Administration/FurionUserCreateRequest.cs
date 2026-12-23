// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Administration;

/// <summary>
/// 创建用户请求
/// </summary>
/// <param name="Username">用户名</param>
/// <param name="DisplayName">显示名</param>
/// <param name="Email">邮箱，没有时为空</param>
/// <param name="Password">明文口令</param>
public sealed record FurionUserCreateRequest(string Username, string DisplayName, string? Email, string Password);
