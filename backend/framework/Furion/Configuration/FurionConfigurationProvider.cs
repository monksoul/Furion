// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Immutable;
using System.Globalization;

namespace Furion.Configuration;

/// <summary>
/// 运行时配置的内存态提供程序
/// </summary>
/// <remarks>
/// 受保护键拒绝写入与删除。
/// 写入串行，读取只读不可变快照。
/// 订阅者异常只记日志，已提交的写入不回滚也不向调用方传播。
/// </remarks>
internal sealed class FurionConfigurationProvider : ConfigurationProvider
{
    /// <summary>
    /// 空节内容
    /// </summary>
    private static readonly Dictionary<string, string?> s_emptySection = [];

    /// <summary>
    /// 日志记录器
    /// </summary>
    private ILogger? _logger;

    /// <summary>
    /// 写同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 运行时层的全部键值
    /// </summary>
    /// <remarks>
    /// 写入在锁内构造新快照后整体替换，读取方始终看到一致的键值视图。
    /// </remarks>
    private ImmutableDictionary<string, string?> _snapshot = ImmutableDictionary.Create<string, string?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 显式声明的机密键
    /// </summary>
    private ImmutableHashSet<string> _secrets = ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 初始化运行时配置提供程序
    /// </summary>
    /// <param name="options">运行时设置选项，默认空</param>
    /// <exception cref="ArgumentOutOfRangeException">持久化方式非法时抛出</exception>
    public FurionConfigurationProvider(FurionConfigurationOptions? options = null)
    {
        Options = options ?? new FurionConfigurationOptions();
        Options.Validate();
    }

    /// <summary>
    /// 运行时配置选项
    /// </summary>
    internal FurionConfigurationOptions Options { get; }

    /// <summary>
    /// 取运行时层当前快照
    /// </summary>
    /// <remarks>
    /// 快照不可变，调用方遍历期间不受并发写入影响。
    /// </remarks>
    /// <returns>运行时层全部键值</returns>
    internal IReadOnlyDictionary<string, string?> Snapshot() => Volatile.Read(ref _snapshot);

    /// <inheritdoc />
    /// <remarks>
    /// 只读不可变快照，不加锁。
    /// </remarks>
    public override bool TryGet(string key, out string? value) => Volatile.Read(ref _snapshot).TryGetValue(key, out value);

    /// <inheritdoc />
    /// <remarks>
    /// 读取提交后的不可变快照，不进入写锁。
    /// </remarks>
    public override IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (parentPath is null)
        {
            foreach (var key in snapshot.Keys)
            {
                var segment = Segment(key, 0);
                if (seen.Add(segment))
                {
                    results.Add(segment);
                }
            }
        }
        else
        {
            var prefix = parentPath + ConfigurationPath.KeyDelimiter;
            foreach (var key in snapshot.Keys)
            {
                if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var segment = Segment(key, prefix.Length);
                    if (seen.Add(segment))
                    {
                        results.Add(segment);
                    }
                }
            }
        }

        foreach (var earlierKey in earlierKeys)
        {
            if (seen.Add(earlierKey))
            {
                results.Add(earlierKey);
            }
        }

        results.Sort(ChildKeyComparer.Instance);
        return results;
    }

    /// <inheritdoc />
    public override void Set(string key, string? value) => Set(key, value, null, false);

    /// <summary>
    /// 写入配置项并触发重载
    /// </summary>
    /// <remarks>
    /// 值未变化时不触发通知。
    /// 机密标记变化时也通知一次。
    /// </remarks>
    /// <param name="key">配置键全路径</param>
    /// <param name="value">配置值，空表示移除对应键</param>
    /// <param name="actor">操作者，可为空</param>
    /// <param name="isSecret">是否把这个键标记为机密键，默认假</param>
    /// <returns>是否发生变更</returns>
    /// <exception cref="ArgumentNullException">配置键为空时抛出</exception>
    /// <exception cref="ArgumentException">配置键为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">配置键非法或命中受保护标记词时抛出</exception>
    public bool Set(string key, string? value, string? actor, bool isSecret = false)
    {
        ValidateKey(key);
        EnsureNotProtected(key);
        var changed = false;
        bool secret;
        lock (_sync)
        {
            var current = Volatile.Read(ref _snapshot);
            var secrets = Volatile.Read(ref _secrets);
            secret = isSecret || secrets.Contains(key) || IsSecretKey(key);
            if (value is null)
            {
                if (current.ContainsKey(key))
                {
                    Volatile.Write(ref _snapshot, current.Remove(key));
                    changed = true;
                }

                if (secrets.Contains(key))
                {
                    Volatile.Write(ref _secrets, secrets.Remove(key));
                }
            }
            else
            {
                if (!current.TryGetValue(key, out var existing) ||
                    !string.Equals(existing, value, StringComparison.Ordinal))
                {
                    Volatile.Write(ref _snapshot, current.SetItem(key, value));
                    changed = true;
                }

                if (isSecret && !secrets.Contains(key))
                {
                    Volatile.Write(ref _secrets, secrets.Add(key));
                    changed = true;
                }
            }
        }

        if (!changed)
        {
            return false;
        }

        _logger?.LogInformation(
            "Configuration key {Key} was {Action} by {Actor}. Secret={IsSecret}.",
            FurionSecurityAudit.Sanitize(key),
            value is null ? "removed" : "set",
            FurionSecurityAudit.Sanitize(string.IsNullOrWhiteSpace(actor) ? FurionDefaults.BrainId : actor),
            secret);
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// 移除配置项并触发重载
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="actor">操作者，可为空</param>
    /// <returns>是否发生变更</returns>
    /// <exception cref="ArgumentNullException">配置键为空时抛出</exception>
    /// <exception cref="ArgumentException">配置键为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">配置键非法或命中受保护标记词时抛出</exception>
    public bool Remove(string key, string? actor = null) => Set(key, null, actor);

    /// <summary>
    /// 移除整个节
    /// </summary>
    /// <param name="section">节路径，空表示根节</param>
    /// <param name="actor">操作者，可为空</param>
    /// <returns>实际变更的键数</returns>
    /// <exception cref="ArgumentException">节路径为空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">节路径非法或节内有受保护键时抛出</exception>
    public int RemoveSection(string? section, string? actor = null) => ReplaceSection(section, s_emptySection, actor);

    /// <summary>
    /// 批量替换整个节
    /// </summary>
    /// <remarks>
    /// 值未变化时不通知。
    /// 仅机密标记变化时也通知一次。
    /// 任一键被拒绝时整节不提交。
    /// </remarks>
    /// <param name="section">节路径，空表示根节</param>
    /// <param name="values">节内相对键值，值为空表示不写入对应键</param>
    /// <param name="actor">操作者，可为空</param>
    /// <param name="secretKeys">额外按机密落盘的相对键，默认空时只按键名判定</param>
    /// <returns>实际变更的键数</returns>
    /// <exception cref="ArgumentNullException">键值集合为空时抛出</exception>
    /// <exception cref="ArgumentException">节路径或相对键为空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">节路径或相对键非法，或命中受保护标记词时抛出</exception>
    public int ReplaceSection(string? section, IReadOnlyDictionary<string, string?> values, string? actor = null, IReadOnlyCollection<string>? secretKeys = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        var prefix = NormalizeSection(section);
        IReadOnlyList<string>? changed;
        lock (_sync)
        {
            var next = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in values)
            {
                var key = Combine(prefix, pair.Key);
                ValidateKey(key);
                if (pair.Value is not null)
                {
                    next[key] = pair.Value;
                }
            }

            changed = CommitSection(prefix, next, secretKeys);
        }

        return ReportSectionReplaced(prefix, actor, changed);
    }

    /// <summary>
    /// 批量替换整个节，值为空的叶子保留现有值
    /// </summary>
    /// <remarks>
    /// 值未变化时不通知。
    /// 保留现有值与机密标记在同一次替换里完成。
    /// 任一键被拒绝时整节不提交。
    /// </remarks>
    /// <param name="section">节路径，空表示根节</param>
    /// <param name="leaves">节内相对叶子键值，值为空表示保留现有值</param>
    /// <param name="actor">操作者，可为空</param>
    /// <param name="secretKeys">额外按机密落盘的相对键，默认空时只按键名判定</param>
    /// <returns>实际变更的键数</returns>
    /// <exception cref="ArgumentNullException">叶子键值清单为空时抛出</exception>
    /// <exception cref="ArgumentException">节路径或相对键为空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">节路径或相对键非法，或命中受保护标记词时抛出</exception>
    internal int ReplaceSectionKeeping(string? section, IReadOnlyList<FurionPluginConfigurationLeaf> leaves, string? actor, IReadOnlyCollection<string>? secretKeys = null)
    {
        ArgumentNullException.ThrowIfNull(leaves);
        var prefix = NormalizeSection(section);
        IReadOnlyList<string>? changed;
        lock (_sync)
        {
            var current = Volatile.Read(ref _snapshot);
            var next = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var leaf in leaves)
            {
                var key = Combine(prefix, leaf.Key);
                ValidateKey(key);
                if (leaf.Value is not null)
                {
                    next[key] = leaf.Value;
                }
                else if (current.TryGetValue(key, out var existing))
                {
                    next[key] = existing;
                }
                else if (leaf.IsNullLiteral)
                {
                    next[key] = null;
                }
            }

            changed = CommitSection(prefix, next, secretKeys);
        }

        return ReportSectionReplaced(prefix, actor, changed);
    }

    /// <summary>
    /// 提交一节的新键值
    /// </summary>
    /// <remarks>
    /// 调用前需持有写锁。
    /// 键值与机密标记都没有变化时返回空。
    /// </remarks>
    /// <param name="prefix">节路径</param>
    /// <param name="next">节内全路径键值</param>
    /// <param name="secretKeys">额外按机密落盘的相对键，可为空</param>
    /// <returns>实际变更的键清单，没有变更时为空</returns>
    /// <exception cref="FurionConfigurationException">相对键非法或命中受保护标记词时抛出</exception>
    private IReadOnlyList<string>? CommitSection(string prefix, Dictionary<string, string?> next, IReadOnlyCollection<string>? secretKeys)
    {
        var current = Volatile.Read(ref _snapshot);
        var secrets = Volatile.Read(ref _secrets);
        var changedKeys = new List<string>();
        foreach (var pair in current)
        {
            if (!IsInSection(pair.Key, prefix))
            {
                continue;
            }

            if (!next.TryGetValue(pair.Key, out var replacement) ||
                !string.Equals(pair.Value, replacement, StringComparison.Ordinal))
            {
                changedKeys.Add(pair.Key);
            }
        }

        foreach (var pair in next)
        {
            if (!current.ContainsKey(pair.Key))
            {
                changedKeys.Add(pair.Key);
            }
        }

        var secretChanged = false;
        if (secretKeys is not null)
        {
            foreach (var secretKey in secretKeys)
            {
                if (string.IsNullOrWhiteSpace(secretKey))
                {
                    continue;
                }

                var secretValueKey = Combine(prefix, secretKey);
                ValidateKey(secretValueKey);
                if ((next.ContainsKey(secretValueKey) || current.ContainsKey(secretValueKey)) && !secrets.Contains(secretValueKey))
                {
                    secrets = secrets.Add(secretValueKey);
                    secretChanged = true;
                }
            }
        }

        if (changedKeys.Count == 0 && !secretChanged)
        {
            return null;
        }

        if (changedKeys.Count > 0)
        {
            foreach (var changedKey in changedKeys)
            {
                EnsureNotProtected(changedKey);
            }

            var builder = current.ToBuilder();
            foreach (var pair in current)
            {
                if (IsInSection(pair.Key, prefix) && !next.ContainsKey(pair.Key))
                {
                    _ = builder.Remove(pair.Key);
                    secrets = secrets.Remove(pair.Key);
                }
            }

            foreach (var pair in next)
            {
                builder[pair.Key] = pair.Value;
            }

            Volatile.Write(ref _snapshot, builder.ToImmutable());
        }

        Volatile.Write(ref _secrets, secrets);
        return changedKeys;
    }

    /// <summary>
    /// 记录节替换并触发重载
    /// </summary>
    /// <param name="prefix">节路径</param>
    /// <param name="actor">操作者，可为空</param>
    /// <param name="changed">实际变更的键清单，可为空</param>
    /// <returns>实际变更的键数</returns>
    private int ReportSectionReplaced(string prefix, string? actor, IReadOnlyList<string>? changed)
    {
        if (changed is null)
        {
            return 0;
        }

        _logger?.LogInformation(
            "Configuration section {Section} was replaced by {Actor}; {Count} key(s) changed.",
            FurionSecurityAudit.Sanitize(prefix),
            FurionSecurityAudit.Sanitize(string.IsNullOrWhiteSpace(actor) ? FurionDefaults.BrainId : actor),
            changed.Count);
        RaiseChanged();
        return changed.Count;
    }

    /// <summary>
    /// 批量恢复配置项并只触发一次重载
    /// </summary>
    /// <remarks>
    /// 值未变化时不通知。
    /// 单个键被拒绝时整批不提交。
    /// </remarks>
    /// <param name="entries">待恢复的配置条目</param>
    /// <returns>实际变更的键数</returns>
    /// <exception cref="ArgumentNullException">条目集合为空时抛出</exception>
    /// <exception cref="ArgumentException">某个键为空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">某个键非法或命中受保护标记词时抛出</exception>
    internal int RestoreEntries(IReadOnlyList<FurionConfigurationStoredEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            return 0;
        }

        var changedKeys = new List<string>();
        lock (_sync)
        {
            var current = Volatile.Read(ref _snapshot);
            var secrets = Volatile.Read(ref _secrets);
            var pending = new List<FurionConfigurationStoredEntry>(entries.Count);
            foreach (var entry in entries)
            {
                ValidateKey(entry.Key);
                EnsureNotProtected(entry.Key);
                if (entry.Value is null)
                {
                    if (current.ContainsKey(entry.Key))
                    {
                        pending.Add(entry);
                    }

                    continue;
                }

                if (!current.TryGetValue(entry.Key, out var existing) ||
                    !string.Equals(existing, entry.Value, StringComparison.Ordinal))
                {
                    pending.Add(entry);
                }
                else if (entry.IsSecret)
                {
                    secrets = secrets.Add(entry.Key);
                }
            }

            if (pending.Count == 0)
            {
                Volatile.Write(ref _secrets, secrets);
                return 0;
            }

            var builder = current.ToBuilder();
            foreach (var entry in pending)
            {
                if (entry.Value is null)
                {
                    _ = builder.Remove(entry.Key);
                    secrets = secrets.Remove(entry.Key);
                }
                else
                {
                    builder[entry.Key] = entry.Value;
                    if (entry.IsSecret)
                    {
                        secrets = secrets.Add(entry.Key);
                    }
                }

                changedKeys.Add(entry.Key);
            }

            Volatile.Write(ref _snapshot, builder.ToImmutable());
            Volatile.Write(ref _secrets, secrets);
        }

        foreach (var key in changedKeys)
        {
            _logger?.LogDebug("Configuration key {Key} was restored from the persisted snapshot.", FurionSecurityAudit.Sanitize(key));
        }

        _logger?.LogInformation("Restored {Count} configuration key(s) from the persisted snapshot.", changedKeys.Count);
        RaiseChanged();
        return changedKeys.Count;
    }

    /// <summary>
    /// 判断键是否被显式声明为机密
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <returns>是否显式声明为机密</returns>
    internal bool IsMarkedSecret(string key) => Volatile.Read(ref _secrets).Contains(key);

    /// <summary>
    /// 按键名启发式判断是否为机密键
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <returns>键名是否含机密标记词</returns>
    internal static bool IsSecretKey(string key) => FurionSecretKeyMatcher.IsSecret(key);

    /// <summary>
    /// 按键名启发式判断是否为受保护键
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <returns>键名是否命中受保护标记词</returns>
    internal static bool IsProtectedKey(string key) => FurionSecretKeyMatcher.IsProtected(key);

    /// <summary>
    /// 拒绝写入或删除受保护键
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <exception cref="FurionConfigurationException">键命中受保护标记词时抛出</exception>
    private static void EnsureNotProtected(string key)
    {
        if (IsProtectedKey(key))
        {
            throw FurionConfigurationException.ProtectedKey(
                $"Configuration key '{key}' is protected and cannot be changed at runtime; set it in the configuration files and restart the host.");
        }
    }

    /// <summary>
    /// 校验配置键
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <exception cref="ArgumentNullException">配置键为空时抛出</exception>
    /// <exception cref="ArgumentException">配置键为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">配置键非法时抛出</exception>
    internal static void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > FurionDefaults.MaxConfigurationKeyLength || key[0] is ':' || key[^1] is ':' ||
            key.Contains("::", StringComparison.Ordinal) || key.Any(char.IsControl))
        {
            throw FurionConfigurationException.InvalidKey(
                "Configuration key '" + FurionSecurityAudit.Sanitize(key) + "' is invalid.");
        }
    }

    /// <summary>
    /// 拼接节路径与相对键
    /// </summary>
    /// <param name="prefix">节路径，空表示根节</param>
    /// <param name="key">相对键，可为空</param>
    /// <returns>配置键全路径</returns>
    internal static string Combine(string prefix, string? key) => prefix.Length == 0 ? key ?? string.Empty :
        key is null or "" ? prefix : prefix + ":" + key;

    /// <summary>
    /// 判断键是否位于指定节内
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="prefix">节路径，空表示根节</param>
    /// <returns>键是否等于节或位于节之下</returns>
    internal static bool IsInSection(string key, string prefix) => prefix.Length == 0 ||
                                                                   key.Equals(prefix,
                                                                       StringComparison.OrdinalIgnoreCase) ||
                                                                   key.StartsWith(prefix + ":",
                                                                       StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 规范化节路径
    /// </summary>
    /// <param name="section">节路径，空表示根节</param>
    /// <returns>规范化后的节路径</returns>
    /// <exception cref="ArgumentException">节路径为空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">节路径非法时抛出</exception>
    internal static string NormalizeSection(string? section)
    {
        if (string.IsNullOrEmpty(section))
        {
            return string.Empty;
        }

        if (string.IsNullOrWhiteSpace(section))
        {
            throw new ArgumentException("The configuration section must not be empty or whitespace.", nameof(section));
        }

        var normalized = section.Trim();
        ValidateKey(normalized);
        return normalized;
    }

    /// <summary>
    /// 绑定日志记录器
    /// </summary>
    /// <param name="logger">日志记录器</param>
    internal void UseLogger(ILogger logger) => _logger = logger;

    /// <summary>
    /// 从配置键取一段子键名
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="start">起始位置</param>
    /// <returns>子键名</returns>
    private static string Segment(string key, int start)
    {
        var index = key.IndexOf(ConfigurationPath.KeyDelimiter, start);
        return index < 0 ? key[start..] : key[start..index];
    }

    /// <summary>
    /// 触发重载
    /// </summary>
    private void RaiseChanged()
    {
        try
        {
            OnReload();
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(exception,
                "A configuration reload subscriber threw after a committed write; the write is kept and other subscribers were notified.");
        }
    }

    /// <summary>
    /// 配置子键排序规则
    /// </summary>
    /// <remarks>
    /// 纯数字子键按数值比较，其余按不区分大小写的序数比较。
    /// </remarks>
    private sealed class ChildKeyComparer : IComparer<string>
    {
        /// <summary>
        /// 共享比较器
        /// </summary>
        public static readonly ChildKeyComparer Instance = new();

        /// <inheritdoc />
        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return -1;
            }

            if (y is null)
            {
                return 1;
            }

            var xNumeric = long.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var xValue);
            var yNumeric = long.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out var yValue);
            return xNumeric && yNumeric
                ? xValue.CompareTo(yValue)
                : string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        }
    }
}
