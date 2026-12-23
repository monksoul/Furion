// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Administration;

/// <summary>
/// 用户行
/// </summary>
/// <param name="Id">用户标识</param>
/// <param name="Username">用户名</param>
/// <param name="DisplayName">显示名</param>
/// <param name="Email">邮箱，没有时为空</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="CreatedAtUtc">创建时间</param>
/// <param name="IsProtected">提供方判定不可删除时为真</param>
public sealed record FurionUserRow(string Id, string Username, string DisplayName, string? Email, bool IsEnabled, DateTimeOffset CreatedAtUtc, bool IsProtected);
