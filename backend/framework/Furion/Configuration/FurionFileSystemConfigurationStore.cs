// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using System.Security;
using System.Security.Cryptography;

namespace Furion.Configuration;

/// <summary>
/// 把运行时配置保存到磁盘文件
/// </summary>
/// <remarks>
/// 文件固定为大脑数据目录下的 <c>configuration.json</c>。
/// 崩溃不会留下半个文件。
/// 读取失败返回空集合，机密值缺少数据保护或解密失败时跳过。
/// </remarks>
internal class FurionFileSystemConfigurationStore : IFurionConfigurationStore, IDisposable
{
    /// <summary>
    /// 落盘文件名
    /// </summary>
    private const string FileName = "configuration.json";

    /// <summary>
    /// 落盘格式版本
    /// </summary>
    private const int FormatVersion = 1;

    /// <summary>
    /// 数据保护用途
    /// </summary>
    private const string ProtectorPurpose = "Furion.Configuration";

    /// <summary>
    /// 落盘绝对路径
    /// </summary>
    private readonly string _path;

    /// <summary>
    /// 机密值保护器，不可用时为空
    /// </summary>
    private readonly IDataProtector? _protector;

    /// <summary>
    /// 数据保护提供程序，不可用时为空
    /// </summary>
    private readonly IDataProtectionProvider? _protectionProvider;

    /// <summary>
    /// 是否由本存储释放数据保护提供程序
    /// </summary>
    private readonly bool _ownsProtectionProvider;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionFileSystemConfigurationStore> _logger;

    /// <summary>
    /// 陈旧临时文件的默认保留时长
    /// </summary>
    private static readonly TimeSpan s_defaultStaleTemporaryAge = TimeSpan.FromHours(1);

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 陈旧临时文件的保留时长
    /// </summary>
    private readonly TimeSpan _staleTemporaryAge;

    /// <summary>
    /// 单写者同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 跨进程写锁文件路径
    /// </summary>
    private readonly string _lockPath;

    /// <summary>
    /// 最近一次写出的内容
    /// </summary>
    private string _lastWritten = string.Empty;

    /// <summary>
    /// 最近一次保存成功的快照代次号
    /// </summary>
    private long _lastGeneration = -1;

    /// <summary>
    /// 初始化文件系统运行时配置存储
    /// </summary>
    /// <param name="environment">宿主环境</param>
    /// <param name="options">大脑配置</param>
    /// <param name="protectionProvider">数据保护提供程序，默认空表示不落机密值</param>
    /// <param name="logger">日志记录器，默认空表示不记录</param>
    /// <param name="ownsProtectionProvider">是否由本存储释放数据保护提供程序，默认假</param>
    /// <param name="timeProvider">时钟，默认系统时钟</param>
    /// <param name="staleTemporaryAge">陈旧临时文件保留时长，默认 1 小时</param>
    /// <exception cref="ArgumentNullException">宿主环境或大脑配置为空时抛出</exception>
    public FurionFileSystemConfigurationStore(IHostEnvironment environment, FurionOptions options, IDataProtectionProvider? protectionProvider = null, ILogger<FurionFileSystemConfigurationStore>? logger = null, bool ownsProtectionProvider = false, TimeProvider? timeProvider = null, TimeSpan? staleTemporaryAge = null)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(options);
        _path = Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, FileName);
        _lockPath = Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, "configuration.lock");
        _protectionProvider = protectionProvider;
        _ownsProtectionProvider = ownsProtectionProvider && protectionProvider is not null;
        _protector = protectionProvider?.CreateProtector(ProtectorPurpose);
        _logger = logger ?? NullLogger<FurionFileSystemConfigurationStore>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _staleTemporaryAge = staleTemporaryAge ?? s_defaultStaleTemporaryAge;
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionConfigurationStoredEntry> Load()
    {
        lock (_sync)
        {
            ClearStaleTemporary();
            if (!File.Exists(_path))
            {
                return [];
            }

            try
            {
                var document = FurionJsonSerializer.Deserialize<StoredDocument>(File.ReadAllText(_path, Encoding.UTF8));
                if (document?.Entries is null)
                {
                    return [];
                }

                if (document.Version != FormatVersion)
                {
                    _logger.LogWarning("Stored configuration at {Path} uses unsupported format version {Version} and was ignored.", _path, document.Version);
                    return [];
                }

                var entries = new List<FurionConfigurationStoredEntry>(document.Entries.Count);
                foreach (var entry in document.Entries)
                {
                    if (string.IsNullOrWhiteSpace(entry.Key))
                    {
                        continue;
                    }

                    var value = entry.Value;
                    if (entry.IsSecret && value is not null)
                    {
                        if (_protector is null)
                        {
                            _logger.LogWarning("Stored secret {Key} was ignored because no data protection provider is available.", entry.Key);
                            continue;
                        }

                        try
                        {
                            value = _protector.Unprotect(value);
                        }
                        catch (CryptographicException ex)
                        {
                            _logger.LogError(ex, "Stored secret {Key} cannot be unprotected with the current key ring and is unavailable until the key ring is restored.", entry.Key);
                            continue;
                        }
                    }

                    entries.Add(new FurionConfigurationStoredEntry(entry.Key, value, entry.IsSecret));
                }

                return entries;
            }
            catch (Exception ex) when (ex is JsonException or FurionSerializationException)
            {
                QuarantineCorruptFile(ex);
                return [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                _logger.LogWarning(ex, "Stored configuration at {Path} could not be read and was ignored.", _path);
                return [];
            }
        }
    }

    /// <summary>
    /// 把损坏的落盘文件改名隔离
    /// </summary>
    /// <remarks>
    /// 隔离后下一次保存从空快照重建，坏文件保留供排查。
    /// </remarks>
    /// <param name="exception">读取失败的原因</param>
    private void QuarantineCorruptFile(Exception exception)
    {
        var quarantinePath = _path + ".corrupt-" + _timeProvider.GetUtcNow().ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        try
        {
            File.Move(_path, quarantinePath, overwrite: true);
            _logger.LogWarning(exception, "Stored configuration at {Path} is corrupt and was moved to {QuarantinePath}; a new file is written on the next save.", _path, quarantinePath);
        }
        catch (Exception moveException) when (moveException is IOException or UnauthorizedAccessException or SecurityException)
        {
            _logger.LogWarning(moveException, "Stored configuration at {Path} is corrupt and could not be quarantined; it is ignored until a save replaces it.", _path);
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">条目集合为空时抛出</exception>
    public void Save(IReadOnlyList<FurionConfigurationStoredEntry> entries, long generation)
    {
        ArgumentNullException.ThrowIfNull(entries);
        lock (_sync)
        {
            if (generation <= _lastGeneration)
            {
                _logger.LogDebug(
                    "Stale configuration snapshot generation {Generation} was rejected; the stored generation is {StoredGeneration}.",
                    generation,
                    _lastGeneration);
                return;
            }
        }

        var payload = new List<StoredEntry>(entries.Count);
        foreach (var entry in entries)
        {
            var value = entry.Value;
            if (entry.IsSecret && value is not null)
            {
                if (_protector is null)
                {
                    _logger.LogWarning("Secret {Key} was not persisted because no data protection provider is available.", entry.Key);
                    continue;
                }

                try
                {
                    value = _protector.Protect(value);
                }
                catch (CryptographicException exception)
                {
                    _logger.LogWarning(exception, "Secret {Key} was not persisted because it could not be protected.", entry.Key);
                    continue;
                }
            }

            payload.Add(new StoredEntry { Key = entry.Key, Value = value, IsSecret = entry.IsSecret });
        }

        var json = FurionJsonSerializer.Serialize(new StoredDocument { Version = FormatVersion, Entries = payload });
        lock (_sync)
        {
            if (generation <= _lastGeneration)
            {
                _logger.LogDebug(
                    "Stale configuration snapshot generation {Generation} was rejected; the stored generation is {StoredGeneration}.",
                    generation,
                    _lastGeneration);
                return;
            }

            if (string.Equals(json, _lastWritten, StringComparison.Ordinal))
            {
                _lastGeneration = generation;
                return;
            }
        }

        using var crossProcessLock = AcquireCrossProcessLock();
        lock (_sync)
        {
            if (generation <= _lastGeneration)
            {
                _logger.LogDebug(
                    "Stale configuration snapshot generation {Generation} was rejected after acquiring the write lock.",
                    generation);
                return;
            }

            if (entries.Count == 0 && !File.Exists(_path) || string.Equals(json, _lastWritten, StringComparison.Ordinal))
            {
                _lastGeneration = generation;
                return;
            }

            try
            {
                var directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    WriteTempFile(temporary, json);
                    File.Move(temporary, _path, overwrite: true);
                }
                finally
                {
                    TryDeleteTemporary(temporary);
                }

                _lastWritten = json;
                _lastGeneration = generation;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or CryptographicException)
            {
                _logger.LogWarning(exception, "Stored configuration at {Path} could not be written; the in-memory value stays effective.", _path);
            }
        }
    }

    /// <summary>
    /// 写临时文件并刷盘
    /// </summary>
    /// <remarks>
    /// 崩溃时不会留下写了一半的目标文件。
    /// </remarks>
    /// <param name="temporary">临时文件路径</param>
    /// <param name="json">待写出内容</param>
    protected virtual void WriteTempFile(string temporary, string json)
    {
        using var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None);
        var bytes = new UTF8Encoding(false).GetBytes(json);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>
    /// 释放本存储拥有的数据保护提供程序
    /// </summary>
    /// <remarks>
    /// 宿主共享的提供程序由容器释放。
    /// </remarks>
    public void Dispose()
    {
        if (_ownsProtectionProvider && _protectionProvider is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    /// <summary>
    /// 获取跨进程写锁
    /// </summary>
    /// <remarks>
    /// 获取失败时记录告警并继续。
    /// </remarks>
    /// <returns>锁句柄，未获取时为空</returns>
    private IDisposable? AcquireCrossProcessLock()
    {
        var directory = Path.GetDirectoryName(_lockPath);
        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            return new FileStream(_lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "The cross-process configuration lock {Path} could not be acquired; the write proceeds with an atomic replacement.", _lockPath);
            return null;
        }
    }

    /// <summary>
    /// 尽力删除临时文件
    /// </summary>
    /// <param name="temporary">临时文件路径</param>
    private void TryDeleteTemporary(string temporary)
    {
        try
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(exception, "Failed to remove the temporary configuration file {Temporary}.", temporary);
        }
    }

    /// <summary>
    /// 清理上次崩溃残留的临时文件
    /// </summary>
    /// <remarks>
    /// 只清理过期或旧格式的临时文件，删除失败只记日志。
    /// </remarks>
    internal void ClearStaleTemporary()
    {
        var directory = Path.GetDirectoryName(_path);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            return;
        }

        TryDeleteTemporary(_path + ".tmp");
        var expiry = _timeProvider.GetUtcNow().UtcDateTime - _staleTemporaryAge;
        try
        {
            foreach (var temporary in Directory.EnumerateFiles(directory, FileName + ".*.tmp"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(temporary) < expiry)
                    {
                        File.Delete(temporary);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    _logger.LogWarning(ex, "Stale temporary file {Temporary} could not be removed.", temporary);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            _logger.LogWarning(ex, "Stale temporary files under {Directory} could not be enumerated.", directory);
        }
    }

    /// <summary>
    /// 配置文件在磁盘上的整体结构
    /// </summary>
    private sealed class StoredDocument
    {
        /// <summary>
        /// 格式版本
        /// </summary>
        public int Version { get; set; }

        /// <summary>
        /// 配置条目，默认空集合
        /// </summary>
        public IReadOnlyList<StoredEntry> Entries { get; set; } = [];
    }

    /// <summary>
    /// 配置文件里的一条配置条目
    /// </summary>
    /// <remarks>
    /// 机密条目的配置值是加密文本。
    /// </remarks>
    private sealed class StoredEntry
    {
        /// <summary>
        /// 配置键，默认空字符串
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// 配置值
        /// </summary>
        public string? Value { get; set; }

        /// <summary>
        /// 是否机密键
        /// </summary>
        public bool IsSecret { get; set; }
    }
}
