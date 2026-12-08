// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 受信作者公钥指纹库的文件实现
/// </summary>
/// <remarks>
/// 文件不存在按空库处理，落盘时目录不存在会自动创建。
/// 配置里的受信指纹不能被管理面删除。
/// 运行时批准的指纹落盘保存，卸载插件不会删掉受信指纹。
/// </remarks>
internal sealed class FurionPackageTrustStore : IFurionPackageTrustStore
{
    /// <summary>
    /// 配置来源标记
    /// </summary>
    private const string ConfigSource = FurionAuthorTrustEntry.ConfigSource;

    /// <summary>
    /// 管理面批准来源标记
    /// </summary>
    private const string AdminSource = FurionAuthorTrustEntry.AdminSource;

    /// <summary>
    /// 无 BOM 的 UTF-8 编码器
    /// </summary>
    private static readonly UTF8Encoding s_utf8NoBom = new(false);

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 条目字典同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 落盘串行锁
    /// </summary>
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    /// <summary>
    /// 受信条目，指纹键大小写不敏感
    /// </summary>
    private readonly Dictionary<string, FurionAuthorTrustEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 受信库文件路径
    /// </summary>
    private readonly string _filePath;

    /// <summary>
    /// 初始化受信作者指纹库
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="timeProvider">时钟，为空时用系统时钟，默认空</param>
    /// <param name="logger">日志记录器，为空时不记录，默认空</param>
    /// <exception cref="ArgumentNullException">配置或宿主环境为空时抛出</exception>
    public FurionPackageTrustStore(FurionOptions options, IHostEnvironment environment,
        TimeProvider? timeProvider = null, ILogger<FurionPackageTrustStore>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        _options = options;
        _environment = environment;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<FurionPackageTrustStore>.Instance;
        _filePath = Path.Combine(_environment.ContentRootPath, _options.PluginHost.DataDirectory, "trust",
            "authorized-keys.json");
        Load();
        MergeConfigEntries();
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionAuthorTrustEntry> Entries
    {
        get
        {
            lock (_sync)
            {
                return [.. _entries.Values.OrderBy(static entry => entry.Fingerprint, StringComparer.Ordinal)];
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">指纹为空时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    public bool Contains(string fingerprint)
    {
        var normalized = NormalizeFingerprint(fingerprint);
        lock (_sync)
        {
            return _entries.ContainsKey(normalized);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// 落盘失败时本次修改回滚，磁盘与内存保持一致。
    /// </remarks>
    /// <exception cref="ArgumentNullException">指纹为空时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    public async Task AddAsync(string fingerprint, string? label, string? approvedBy,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeFingerprint(fingerprint);
        cancellationToken.ThrowIfCancellationRequested();
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            FurionAuthorTrustEntry? previous;
            lock (_sync)
            {
                if (_entries.TryGetValue(normalized, out var existing) && existing.Source == ConfigSource)
                {
                    return;
                }

                previous = existing;
                _entries[normalized] =
                    new FurionAuthorTrustEntry(normalized, string.IsNullOrWhiteSpace(label) ? null : label,
                        _timeProvider.GetUtcNow(), AdminSource)
                    {
                        ApprovedBy = string.IsNullOrWhiteSpace(approvedBy) ? existing?.ApprovedBy : approvedBy
                    };
            }

            try
            {
                Persist();
            }
            catch
            {
                Restore(fingerprint, previous);
                throw;
            }
        }
        finally
        {
            _writeGate.Release();
        }

        _logger.LogInformation("Author fingerprint {Fingerprint} was approved and added to the trusted author store.",
            fingerprint);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 落盘失败时本次修改回滚，磁盘与内存保持一致。
    /// </remarks>
    /// <exception cref="ArgumentNullException">指纹为空时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    public async Task RemoveAsync(string fingerprint, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeFingerprint(fingerprint);
        cancellationToken.ThrowIfCancellationRequested();
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            FurionAuthorTrustEntry? previous;
            lock (_sync)
            {
                if (!_entries.TryGetValue(normalized, out var existing) || existing.Source == ConfigSource)
                {
                    return;
                }

                previous = existing;
                _entries.Remove(normalized);
            }

            try
            {
                Persist();
            }
            catch
            {
                Restore(normalized, previous);
                throw;
            }
        }
        finally
        {
            _writeGate.Release();
        }

        _logger.LogInformation("Author fingerprint {Fingerprint} was revoked from the trusted author store.",
            normalized);
    }

    /// <summary>
    /// 从受信库文件装载已批准指纹
    /// </summary>
    /// <remarks>
    /// 内容损坏时按空库处理。
    /// 落盘条目的来源字段不参与信任判定，一律按运行时批准装载。
    /// </remarks>
    private void Load()
    {
        if (!File.Exists(_filePath))
        {
            return;
        }

        PersistedDocument? persisted;
        try
        {
            var json = File.ReadAllText(_filePath, s_utf8NoBom);
            persisted = JsonSerializer.Deserialize<PersistedDocument>(json, s_jsonOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                       or NotSupportedException or ArgumentException)
        {
            _logger.LogWarning(ex,
                "The trusted author store at {Path} is unreadable and was ignored for this start; runtime approvals can be re-added from the management surface.",
                _filePath);
            QuarantineUnreadableFile();
            return;
        }

        if (persisted?.Entries is null)
        {
            return;
        }

        foreach (var entry in persisted.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Fingerprint))
            {
                continue;
            }

            if (string.Equals(entry.Source, ConfigSource, StringComparison.Ordinal))
            {
                _logger.LogWarning(
                    "The trusted author store at {Path} contains an entry that claims the static config source; the source of persisted entries is not trusted and the entry is downgraded to a runtime approval. Move the fingerprint to Furion:PluginHost:TrustedAuthors if it must stay config-trusted.",
                    _filePath);
            }

            try
            {
                var normalized = NormalizeFingerprint(entry.Fingerprint);
                _entries[normalized] = new FurionAuthorTrustEntry(
                    normalized,
                    entry.Label,
                    entry.AddedAtUtc,
                    AdminSource)
                {
                    ApprovedBy = entry.ApprovedBy
                };
            }
            catch (ArgumentException ex)
            {
                _logger.LogWarning(ex, "Ignoring malformed trusted author entry {Fingerprint} in {Path}.",
                    entry.Fingerprint, _filePath);
            }
        }
    }

    /// <summary>
    /// 把损坏的受信库文件挪到同目录留档
    /// </summary>
    /// <remarks>
    /// 挪动遇到 IO 错误或权限不足时只记日志，不阻断宿主启动。
    /// </remarks>
    private void QuarantineUnreadableFile()
    {
        try
        {
            var quarantinePath = _filePath + ".invalid-" +
                                 _timeProvider.GetUtcNow().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            File.Move(_filePath, quarantinePath, overwrite: true);
            _logger.LogWarning("The unreadable trusted author store was moved to {Path}.", quarantinePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex,
                "The unreadable trusted author store could not be moved aside; it will be ignored until repaired.");
        }
    }

    /// <summary>
    /// 合并配置静态受信指纹
    /// </summary>
    /// <remarks>
    /// 配置指纹一律标记 <c>config</c>，覆盖同指纹的运行时批准来源。
    /// </remarks>
    private void MergeConfigEntries()
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var fingerprint in _options.PluginHost.TrustedAuthors)
        {
            if (string.IsNullOrWhiteSpace(fingerprint))
            {
                continue;
            }

            _entries[fingerprint] = new FurionAuthorTrustEntry(fingerprint, null, now, ConfigSource);
        }
    }

    /// <summary>
    /// 校验并归一化作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 指纹是作者公钥 SPKI DER 的 SHA-256 摘要。
    /// 固定 64 个十六进制字符。
    /// </remarks>
    /// <param name="fingerprint">作者公钥指纹，大小写不敏感</param>
    /// <returns>大写形式的指纹</returns>
    /// <exception cref="ArgumentNullException">指纹为空时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    private static string NormalizeFingerprint(string fingerprint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);
        if (fingerprint.Length != 64 || !fingerprint.All(Uri.IsHexDigit))
        {
            throw new ArgumentException(
                "The fingerprint must be a 64-character hexadecimal SHA-256 digest of the author public key.",
                nameof(fingerprint));
        }

        return fingerprint.ToUpperInvariant();
    }

    /// <summary>
    /// 回滚一条内存改动
    /// </summary>
    /// <param name="fingerprint">作者指纹</param>
    /// <param name="previous">改动前的条目，为空表示恢复为不存在</param>
    private void Restore(string fingerprint, FurionAuthorTrustEntry? previous)
    {
        lock (_sync)
        {
            if (previous is null)
            {
                _entries.Remove(fingerprint);
            }
            else
            {
                _entries[fingerprint] = previous;
            }
        }
    }

    /// <summary>
    /// 持久化受信库
    /// </summary>
    /// <remarks>
    /// 只持久化运行时批准的条目。
    /// </remarks>
    private void Persist()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        List<PersistedEntry> persisted;
        lock (_sync)
        {
            persisted =
            [
                .. _entries.Values.Where(static entry => entry.Source == AdminSource)
                    .OrderBy(static entry => entry.Fingerprint, StringComparer.Ordinal).Select(static entry =>
                        new PersistedEntry(entry.Fingerprint, entry.Label, entry.AddedAtUtc, entry.Source,
                            entry.ApprovedBy)).ToArray()
            ];
        }

        var document = new PersistedDocument(persisted);
        var json = JsonSerializer.Serialize(document, s_jsonOptions);
        var trustDirectory = Path.GetDirectoryName(_filePath)!;
        var dataDirectory = Path.GetDirectoryName(trustDirectory);
        FurionAtomicFileWriter.Write(_filePath, s_utf8NoBom.GetBytes(json), "package trust", null, dataDirectory);
    }

    /// <summary>
    /// 受信库序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_jsonOptions =
        new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// 受信库落盘 JSON 的根对象
    /// </summary>
    /// <param name="Entries">持久化条目</param>
    private sealed record PersistedDocument(IReadOnlyList<PersistedEntry> Entries);

    /// <summary>
    /// 受信库落盘条目
    /// </summary>
    /// <param name="Fingerprint">公钥指纹</param>
    /// <param name="Label">管理员可读标签</param>
    /// <param name="AddedAtUtc">加入时间</param>
    /// <param name="Source">条目来源</param>
    /// <param name="ApprovedBy">批准人标识，旧文件没有这个字段时为空，默认空</param>
    private sealed record PersistedEntry(
        string Fingerprint,
        string? Label,
        DateTimeOffset AddedAtUtc,
        string Source,
        string? ApprovedBy = null);
}
