// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 用户实体，对应 Users 表的一行
/// </summary>
/// <remarks>
/// 用户名全系统唯一，不按租户区分。
/// </remarks>
public sealed class FurionIdentityUser
{
    /// <summary>
    /// 主键
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// 登录用户名，默认空
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// 用户名规范化值，大写去首尾空白，默认空
    /// </summary>
    /// <remarks>
    /// 登录查询按本列匹配，不要转换用户名的大小写。
    /// 保存用户时自动写入，用户名只改大小写不会产生第二个账号。
    /// </remarks>
    public string NormalizedUsername { get; set; } = string.Empty;

    /// <summary>
    /// 显示名，默认空
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 邮箱
    /// </summary>
    public string? Email { get; set; }

    /// <summary>
    /// 口令散列，默认空
    /// </summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// 是否启用，默认真
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// 是否必须先修改口令，默认假
    /// </summary>
    /// <remarks>
    /// 初始管理员与管理员重置口令后为真，自助改密成功后清除。
    /// </remarks>
    public bool MustChangePassword { get; set; }

    /// <summary>
    /// 创建时间，协调世界时 UTC，保存时写入
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// 令牌版本，吊销时自增使访问令牌失效
    /// </summary>
    public int TokenVersion { get; set; }

    /// <summary>
    /// 连续登录失败次数
    /// </summary>
    public int AccessFailedCount { get; set; }

    /// <summary>
    /// 锁定截止时刻，空表示未锁定
    /// </summary>
    public DateTimeOffset? LockoutEnd { get; set; }

    /// <summary>
    /// 归属租户标识，没有时为空
    /// </summary>
    public string? TenantId { get; set; }
}
