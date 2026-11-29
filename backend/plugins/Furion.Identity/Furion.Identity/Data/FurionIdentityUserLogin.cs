// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 外部身份绑定实体
/// </summary>
/// <remarks>
/// 提供者、外部唯一键与租户三者组成联合主键。
/// 一个用户可以绑定多个外部身份。
/// </remarks>
internal sealed class FurionIdentityUserLogin
{
    /// <summary>
    /// 归属用户主键
    /// </summary>
    public int UserId { get; set; }

    /// <summary>
    /// 外部身份提供者标识，默认空
    /// </summary>
    public string ProviderId { get; set; } = string.Empty;

    /// <summary>
    /// 外部唯一键，默认空
    /// </summary>
    public string ExternalKey { get; set; } = string.Empty;

    /// <summary>
    /// 归属租户标识，默认空表示没有租户
    /// </summary>
    /// <remarks>
    /// 同一外部身份在不同租户下各占一行。
    /// </remarks>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>
    /// 绑定时刻，保存时写入
    /// </summary>
    public DateTime CreatedAt { get; set; }
}
