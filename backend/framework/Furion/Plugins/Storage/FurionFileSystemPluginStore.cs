// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Plugins.Storage;

/// <summary>
/// 文件系统插件记录存储，把记录存成磁盘文件
/// </summary>
/// <remarks>
/// 每个插件一个记录文件，损坏时改名保留，不阻断装载。
/// 文件读取失败原样上抛，不把插件从记录清单里抹掉。
/// 可以并发调用。
/// </remarks>
internal sealed class FurionFileSystemPluginStore : IFurionPluginStore
{
    /// <summary>
    /// 记录目录路径
    /// </summary>
    private readonly string _directory;

    /// <summary>
    /// 大脑数据目录，跨进程写锁放在这里
    /// </summary>
    private readonly string _dataDirectory;

    /// <summary>
    /// 读写串行锁
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 最近一次加载时被隔离的记录对应插件标识
    /// </summary>
    private IReadOnlySet<string> _quarantinedPluginIds = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// JSON 序列化选项
    /// </summary>
    /// <remarks>
    /// 非 ASCII 字符不转义。
    /// </remarks>
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    /// <summary>
    /// 初始化文件系统插件记录存储
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="logger">日志记录器，默认空，为空时用空日志记录器</param>
    /// <param name="timeProvider">时钟，默认空，为空时用系统时钟</param>
    /// <exception cref="ArgumentNullException">大脑配置或宿主环境为空时抛出</exception>
    public FurionFileSystemPluginStore(FurionOptions options, IHostEnvironment environment, ILogger<FurionFileSystemPluginStore>? logger = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        _logger = logger ?? NullLogger<FurionFileSystemPluginStore>.Instance;
        var root = Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory);
        _directory = Path.Combine(root, "records");
        _dataDirectory = root;
        FurionAtomicFileWriter.CleanStaleTemporaryFiles(_directory, TimeSpan.FromMinutes(10), timeProvider ?? TimeProvider.System, _logger);
    }

    /// <inheritdoc />
    /// <exception cref="IOException">记录文件读取失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">记录文件没有读取权限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return LoadCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件记录为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空、只含空白或格式非法时抛出</exception>
    /// <exception cref="IOException">记录文件写入失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">记录文件没有写入权限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        var pluginId = record.PluginId;
        if (string.IsNullOrWhiteSpace(pluginId) || !FurionPluginIds.IsValid(pluginId))
        {
            throw new ArgumentException($"Invalid plugin id '{pluginId}'.", nameof(record));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_directory);
            await WriteFileAsync(pluginId + ".json", ToPersisted(record), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空、只含空白或格式非法时抛出</exception>
    /// <exception cref="IOException">记录文件删除失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">记录文件没有删除权限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (!FurionPluginIds.IsValid(pluginId))
        {
            throw new ArgumentException($"Invalid plugin id '{pluginId}'.", nameof(pluginId));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var path = GetRecordFilePath(pluginId + ".json");
            if (!File.Exists(path))
            {
                return;
            }

            File.Delete(path);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// 最近一次加载时被隔离的记录对应插件标识
    /// </summary>
    public IReadOnlySet<string> QuarantinedPluginIds => _quarantinedPluginIds;

    /// <summary>
    /// 装载全部记录
    /// </summary>
    /// <remarks>
    /// 反序列化失败时改名保留并记日志，不阻断其余记录。
    /// 文件读取失败时跳过该记录并记警告，记录标为隔离，安装目录保留。
    /// </remarks>
    /// <returns>插件记录清单</returns>
    private IReadOnlyList<FurionPluginRecord> LoadCore()
    {
        if (!Directory.Exists(_directory))
        {
            return [];
        }

        var records = new List<FurionPluginRecord>();
        var quarantined = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            try
            {
                if (DeserializeRecord(File.ReadAllText(file)) is { } persisted)
                {
                    records.Add(FromPersisted(persisted));
                }
            }
            catch (FurionPluginStoreException ex)
            {
                var pluginId = Path.GetFileNameWithoutExtension(file);
                if (FurionPluginIds.IsValid(pluginId))
                {
                    quarantined.Add(pluginId);
                }

                var invalidPath = file + ".invalid";
                try
                {
                    File.Move(file, invalidPath, overwrite: true);
                    _logger.LogError(ex, "Plugin record file {File} is unreadable and was moved to {InvalidFile}. ErrorCode={ErrorCode}.", Path.GetFileName(file), Path.GetFileName(invalidPath), FurionDefaults.PluginStoreUnreadableCode);
                }
                catch (Exception moveException) when (moveException is IOException or UnauthorizedAccessException)
                {
                    _logger.LogError(moveException, "Plugin record file {File} is unreadable and could not be quarantined; it is skipped for this load. ErrorCode={ErrorCode}.", Path.GetFileName(file), FurionDefaults.PluginStoreUnreadableCode);
                }
            }
            catch (Exception readException) when (readException is IOException or UnauthorizedAccessException)
            {
                var pluginId = Path.GetFileNameWithoutExtension(file);
                if (FurionPluginIds.IsValid(pluginId))
                {
                    quarantined.Add(pluginId);
                }

                _logger.LogWarning(readException, "Plugin record file {File} could not be read and is skipped for this load; its install directory is kept. ErrorCode={ErrorCode}.", Path.GetFileName(file), FurionDefaults.PluginStoreUnreadableCode);
            }
        }

        _quarantinedPluginIds = quarantined.ToFrozenSet(StringComparer.Ordinal);
        return records;
    }

    /// <summary>
    /// 计算记录文件完整路径
    /// </summary>
    /// <param name="fileName">记录文件名</param>
    /// <returns>记录文件完整路径</returns>
    /// <exception cref="ArgumentException">记录文件越出记录目录时抛出</exception>
    private string GetRecordFilePath(string fileName)
    {
        var path = Path.GetFullPath(Path.Combine(_directory, fileName));
        return !FurionPluginPaths.IsWithin(Path.GetFullPath(_directory), path)
            ? throw new ArgumentException($"Record file '{fileName}' escapes the record directory.", nameof(fileName))
            : path;
    }

    /// <summary>
    /// 原子写入单记录文件
    /// </summary>
    /// <param name="fileName">文件名</param>
    /// <param name="record">持久化记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentException">记录文件越出记录目录时抛出</exception>
    /// <exception cref="IOException">写入或替换文件失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">记录文件没有写入权限时抛出</exception>
    private async Task WriteFileAsync(string fileName, FurionPersistedPluginRecord record, CancellationToken cancellationToken)
    {
        var path = GetRecordFilePath(fileName);
        await FurionAtomicFileWriter.WriteTextAsync(path, FurionJsonSerializer.Serialize(record, s_jsonOptions), "plugin record", _logger, _dataDirectory, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 反序列化单记录文件
    /// </summary>
    /// <param name="json">JSON 文本</param>
    /// <returns>持久化记录，无内容时为空</returns>
    /// <exception cref="FurionPluginStoreException">文件损坏时抛出</exception>
    private FurionPersistedPluginRecord? DeserializeRecord(string json)
    {
        try
        {
            return FurionJsonSerializer.Deserialize<FurionPersistedPluginRecord>(json, s_jsonOptions);
        }
        catch (Exception ex) when (ex is FurionSerializationException or JsonException)
        {
            throw new FurionPluginStoreException("The plugin record file is corrupted and cannot be read.", ex);
        }
    }

    /// <summary>
    /// 转换为持久化记录
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <returns>持久化记录</returns>
    private static FurionPersistedPluginRecord ToPersisted(FurionPluginRecord record) => new()
    {
        PluginId = record.PluginId,
        Manifest = record.Manifest,
        State = record.State,
        InstalledAtUtc = record.InstalledAtUtc,
        Failure = record.Failure,
        Entry = record.Entry,
        Signed = record.Signed,
        Signature = record.Signature,
        TrustStatus = record.TrustStatus
    };

    /// <summary>
    /// 转换为插件记录
    /// </summary>
    /// <param name="persisted">持久化记录</param>
    /// <returns>插件记录，安装目录由注册中心推导</returns>
    private static FurionPluginRecord FromPersisted(FurionPersistedPluginRecord persisted) => new()
    {
        PluginId = persisted.PluginId,
        Manifest = persisted.Manifest,
        State = persisted.State,
        InstallPath = string.Empty,
        InstalledAtUtc = persisted.InstalledAtUtc,
        Failure = persisted.Failure,
        Entry = persisted.Entry,
        Signature = persisted.Signature,
        TrustStatus = persisted.TrustStatus
    };

    /// <summary>
    /// 持久化插件记录
    /// </summary>
    private sealed class FurionPersistedPluginRecord
    {
        /// <summary>
        /// 插件标识
        /// </summary>
        public required string PluginId { get; set; }

        /// <summary>
        /// 插件清单
        /// </summary>
        public required FurionPluginManifest Manifest { get; set; }

        /// <summary>
        /// 运行状态
        /// </summary>
        public required FurionPluginState State { get; set; }

        /// <summary>
        /// 安装时间，UTC
        /// </summary>
        public required DateTimeOffset InstalledAtUtc { get; set; }

        /// <summary>
        /// 失败摘要
        /// </summary>
        public string? Failure { get; set; }

        /// <summary>
        /// 入口
        /// </summary>
        public string? Entry { get; set; }

        /// <summary>
        /// 是否携带作者签名
        /// </summary>
        public bool Signed { get; set; }

        /// <summary>
        /// 作者签名信息
        /// </summary>
        public FurionPluginSignature? Signature { get; set; }

        /// <summary>
        /// 作者信任状态
        /// </summary>
        public FurionPackageTrustStatus TrustStatus { get; set; }
    }
}
