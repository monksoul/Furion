// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Security;

/// <summary>
/// 身份账号持久锁定退避记录
/// </summary>
/// <remarks>
/// 同一账号在退避窗口内最多按原生时长触发 <see cref="MaxPersistentLockoutsPerWindow"/> 次持久锁定。
/// 超出预算后每次锁定把时长翻倍，最长 <see cref="MaxLockoutHours"/> 小时。
/// 退避状态按账号在进程内保留，实例按插件容器单例注册，线程安全。
/// </remarks>
internal sealed class FurionIdentityPersistentLockoutBackoff
{
    /// <summary>
    /// 退避窗口内按原生时长锁定的预算次数
    /// </summary>
    public const int MaxPersistentLockoutsPerWindow = 3;

    /// <summary>
    /// 持久锁定退避窗口
    /// </summary>
    private static readonly TimeSpan s_window = TimeSpan.FromHours(WindowHours);

    /// <summary>
    /// 持久锁定退避窗口小时数
    /// </summary>
    public const int WindowHours = 24;

    /// <summary>
    /// 放大的锁定时长上限小时数
    /// </summary>
    public const int MaxLockoutHours = 24;

    /// <summary>
    /// 统计账号在退避窗口内的持久锁定次数
    /// </summary>
    /// <param name="normalizedUserName">规范化用户名</param>
    /// <param name="nowUtc">当前时刻</param>
    /// <returns>窗口内的持久锁定次数</returns>
    /// <exception cref="ArgumentNullException">规范化用户名为空时抛出</exception>
    public int CountWithin(string normalizedUserName, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(normalizedUserName);
        lock (_sync)
        {
            if (!_persistentLockouts.TryGetValue(normalizedUserName, out var occurrences))
            {
                return 0;
            }

            occurrences.RemoveAll(at => nowUtc - at >= s_window);
            if (occurrences.Count == 0)
            {
                _persistentLockouts.Remove(normalizedUserName);
                return 0;
            }

            return occurrences.Count;
        }
    }

    /// <summary>
    /// 退避状态同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 账号到退避窗口内持久锁定时刻的映射
    /// </summary>
    private readonly Dictionary<string, List<DateTimeOffset>> _persistentLockouts = new(StringComparer.Ordinal);

    /// <summary>
    /// 记录一次持久锁定
    /// </summary>
    /// <param name="normalizedUserName">规范化用户名</param>
    /// <param name="nowUtc">当前时刻</param>
    /// <exception cref="ArgumentNullException">规范化用户名为空时抛出</exception>
    public void Record(string normalizedUserName, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(normalizedUserName);
        lock (_sync)
        {
            if (!_persistentLockouts.TryGetValue(normalizedUserName, out var occurrences))
            {
                occurrences = [];
                _persistentLockouts[normalizedUserName] = occurrences;
            }

            occurrences.RemoveAll(at => nowUtc - at >= s_window);
            occurrences.Add(nowUtc);
        }
    }

    /// <summary>
    /// 判断账号在退避窗口内是否还有持久锁定预算
    /// </summary>
    /// <param name="normalizedUserName">规范化用户名</param>
    /// <param name="nowUtc">当前时刻</param>
    /// <returns>还有预算时为真</returns>
    /// <exception cref="ArgumentNullException">规范化用户名为空时抛出</exception>
    public bool HasBudget(string normalizedUserName, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(normalizedUserName);
        lock (_sync)
        {
            if (!_persistentLockouts.TryGetValue(normalizedUserName, out var occurrences))
            {
                return true;
            }

            occurrences.RemoveAll(at => nowUtc - at >= s_window);
            if (occurrences.Count == 0)
            {
                _persistentLockouts.Remove(normalizedUserName);
                return true;
            }

            return occurrences.Count < MaxPersistentLockoutsPerWindow;
        }
    }

    /// <summary>
    /// 清除指定账号的退避记录
    /// </summary>
    /// <remarks>
    /// 账号成功登录后清除，之后的失败重新累计。
    /// </remarks>
    /// <param name="normalizedUserName">规范化用户名</param>
    /// <exception cref="ArgumentNullException">规范化用户名为空时抛出</exception>
    public void ResetFor(string normalizedUserName)
    {
        ArgumentNullException.ThrowIfNull(normalizedUserName);
        lock (_sync)
        {
            _ = _persistentLockouts.Remove(normalizedUserName);
        }
    }

    /// <summary>
    /// 清空全部退避记录
    /// </summary>
    public void Reset()
    {
        lock (_sync)
        {
            _persistentLockouts.Clear();
        }
    }
}
