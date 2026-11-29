// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 用户目录行，一个用户一条记录
/// </summary>
/// <remarks>
/// 只读数据，属性只能在创建对象时赋值。
/// </remarks>
public sealed class FurionUserDirectoryRow
{
    /// <summary>
    /// 构造用户目录行
    /// </summary>
    /// <param name="id">用户标识</param>
    /// <param name="username">登录用户名</param>
    /// <param name="displayName">显示名</param>
    /// <param name="email">邮箱，没有时为空</param>
    /// <param name="isEnabled">是否启用</param>
    /// <param name="createdAt">创建时间，协调世界时 UTC</param>
    public FurionUserDirectoryRow(int id, string username, string displayName, string? email, bool isEnabled, DateTime createdAt)
    {
        Id = id;
        Username = username;
        DisplayName = displayName;
        Email = email;
        IsEnabled = isEnabled;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// 用户标识
    /// </summary>
    public int Id { get; init; }

    /// <summary>
    /// 登录用户名
    /// </summary>
    public string Username { get; init; }

    /// <summary>
    /// 显示名
    /// </summary>
    public string DisplayName { get; init; }

    /// <summary>
    /// 邮箱，没有时为空
    /// </summary>
    public string? Email { get; init; }

    /// <summary>
    /// 是否启用
    /// </summary>
    public bool IsEnabled { get; init; }

    /// <summary>
    /// 创建时间，协调世界时 UTC
    /// </summary>
    public DateTime CreatedAt { get; init; }
}
