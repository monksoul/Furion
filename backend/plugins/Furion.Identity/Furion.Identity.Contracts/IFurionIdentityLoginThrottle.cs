// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 登录失败锁定契约
/// </summary>
/// <remarks>
/// 锁定状态默认存在进程内存里，多副本之间不共享，暴力破解可跨实例绕过。
/// 多副本部署必须在网关层对登录与续期端点限流。
/// 实现不得同步等待。
/// </remarks>
public interface IFurionIdentityLoginThrottle
{
    /// <summary>
    /// 判断用户名与客户端地址组合是否锁定
    /// </summary>
    /// <remarks>
    /// 客户端地址为空时这些请求共用一个占位地址计数。
    /// </remarks>
    /// <param name="username">用户名</param>
    /// <param name="clientAddress">客户端地址，未知时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>锁定时返回真</returns>
    /// <exception cref="ArgumentNullException">用户名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户名为空或只含空白时抛出</exception>
    Task<bool> IsLockedAsync(string username, string? clientAddress, CancellationToken cancellationToken = default);

    /// <summary>
    /// 记录一次登录失败，累计到阈值即锁定
    /// </summary>
    /// <param name="username">用户名</param>
    /// <param name="clientAddress">客户端地址，未知时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">用户名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户名为空或只含空白时抛出</exception>
    Task RecordFailureAsync(string username, string? clientAddress, CancellationToken cancellationToken = default);

    /// <summary>
    /// 清除账号的全部失败记录
    /// </summary>
    /// <param name="username">用户名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">用户名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户名为空或只含空白时抛出</exception>
    Task ResetAsync(string username, CancellationToken cancellationToken = default);

    /// <summary>
    /// 判断本次锁定是否需要写审计
    /// </summary>
    /// <remarks>
    /// 默认每次锁定都写，实现可按锁窗口去重时返回假。
    /// </remarks>
    /// <param name="username">用户名</param>
    /// <param name="clientAddress">客户端地址，未知时为空</param>
    /// <returns>需要写审计时返回真</returns>
    bool ShouldAuditLockout(string username, string? clientAddress) => true;
}
