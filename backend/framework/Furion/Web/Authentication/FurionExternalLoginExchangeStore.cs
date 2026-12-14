// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Web.Authentication;

/// <summary>
/// 外部登录完成码的一次性存储
/// </summary>
/// <remarks>
/// 完成码有效期两分钟，只保存在进程内。
/// 多实例部署需让回调和兑换命中同一实例。
/// </remarks>
internal sealed class FurionExternalLoginExchangeStore
{
    /// <summary>
    /// 完成码有效期
    /// </summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    /// <summary>
    /// 完成码记录上限
    /// </summary>
    private const int MaxEntries = 4096;

    /// <summary>
    /// 完成码记录表
    /// </summary>
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>
    /// 记录表同步对象
    /// </summary>
    private readonly object _sync = new();

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化完成码存储
    /// </summary>
    /// <param name="timeProvider">时间提供器，默认空取系统时钟</param>
    public FurionExternalLoginExchangeStore(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 保存登录结果并签发完成码
    /// </summary>
    /// <param name="providerId">认证方式插件标识</param>
    /// <param name="response">登录成功响应</param>
    /// <returns>一次性的完成码</returns>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentNullException">登录成功响应为空时抛出</exception>
    public string Issue(string providerId, FurionLoginResponse response)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentNullException.ThrowIfNull(response);

        var now = _timeProvider.GetUtcNow();
        lock (_sync)
        {
            PruneExpired(now);
            if (_entries.Count >= MaxEntries)
            {
                RemoveOldest();
            }

            string code;
            do
            {
                code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            }
            while (_entries.ContainsKey(code));

            _entries.Add(code, new Entry(providerId, response, now + Lifetime));
            return code;
        }
    }

    /// <summary>
    /// 取走并删除登录结果
    /// </summary>
    /// <param name="providerId">认证方式插件标识</param>
    /// <param name="code">一次性完成码</param>
    /// <returns>登录成功响应，无效、过期、重放或提供方不匹配时为空</returns>
    public FurionLoginResponse? Take(string providerId, string? code)
    {
        if (string.IsNullOrWhiteSpace(providerId) || string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        lock (_sync)
        {
            PruneExpired(now);
            if (!_entries.TryGetValue(code, out var entry)
                || !string.Equals(entry.ProviderId, providerId, StringComparison.Ordinal))
            {
                return null;
            }

            _entries.Remove(code);
            return entry.Response;
        }
    }

    /// <summary>
    /// 清除已过期记录
    /// </summary>
    /// <param name="now">当前时间</param>
    private void PruneExpired(DateTimeOffset now)
    {
        List<string>? expired = null;
        foreach (var (code, entry) in _entries)
        {
            if (entry.ExpiresAtUtc > now)
            {
                continue;
            }

            expired ??= [];
            expired.Add(code);
        }

        if (expired is null)
        {
            return;
        }

        foreach (var code in expired)
        {
            _entries.Remove(code);
        }
    }

    /// <summary>
    /// 删除最早到期的记录
    /// </summary>
    private void RemoveOldest()
    {
        string? oldest = null;
        var expiresAtUtc = DateTimeOffset.MaxValue;
        foreach (var (code, entry) in _entries)
        {
            if (entry.ExpiresAtUtc < expiresAtUtc)
            {
                oldest = code;
                expiresAtUtc = entry.ExpiresAtUtc;
            }
        }

        if (oldest is not null)
        {
            _entries.Remove(oldest);
        }
    }

    /// <summary>
    /// 一次登录结果
    /// </summary>
    /// <param name="ProviderId">认证方式插件标识</param>
    /// <param name="Response">登录成功响应</param>
    /// <param name="ExpiresAtUtc">过期时间</param>
    private sealed record Entry(string ProviderId, FurionLoginResponse Response, DateTimeOffset ExpiresAtUtc);
}
