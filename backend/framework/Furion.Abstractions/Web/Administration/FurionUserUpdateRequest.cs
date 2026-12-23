// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Administration;

/// <summary>
/// 更新用户请求
/// </summary>
/// <param name="DisplayName">显示名</param>
/// <param name="Email">邮箱，没有时为空</param>
/// <param name="IsEnabled">是否启用</param>
public sealed record FurionUserUpdateRequest(string DisplayName, string? Email, bool IsEnabled);
