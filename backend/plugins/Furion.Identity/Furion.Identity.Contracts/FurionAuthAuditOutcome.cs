// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 登录审计结果
/// </summary>
/// <remarks>
/// 数值持久化到数据库，不得改动。
/// </remarks>
public enum FurionAuthAuditOutcome
{
    /// <summary>
    /// 未知结局，默认值
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 登录成功
    /// </summary>
    Succeeded = 1,

    /// <summary>
    /// 凭据无效
    /// </summary>
    Failed = 2,

    /// <summary>
    /// 账号已锁定
    /// </summary>
    LockedOut = 3,

    /// <summary>
    /// 令牌已吊销
    /// </summary>
    Revoked = 4,

    /// <summary>
    /// 已消耗的刷新令牌在 10 秒宽限期后重放
    /// </summary>
    /// <remarks>
    /// 重放后用户全部刷新令牌吊销。
    /// </remarks>
    RefreshTokenReuse = 5,

    /// <summary>
    /// 已消耗的刷新令牌在宽限期内被另一个客户端重放
    /// </summary>
    /// <remarks>
    /// 宽限期内的跨客户端重放同样吊销用户全部刷新令牌。
    /// </remarks>
    RefreshTokenReuseFromOtherClient = 6
}
