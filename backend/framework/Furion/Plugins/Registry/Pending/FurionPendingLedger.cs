// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 持久化到文件的插件待办清单
/// </summary>
/// <remarks>
/// 文件损坏时改名保留，再按空清单重建。
/// 文件暂时读不到时保留原文件，稍后重试，重试前不写台账。
/// 清理连续失败达到上限后标记放弃，不再重试。
/// </remarks>
internal sealed class FurionPendingLedger
{
    /// <summary>
    /// 清单文件路径
    /// </summary>
    private readonly string _filePath;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPendingLedger> _logger;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 读写串行锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 当前进程内的台账文档
    /// </summary>
    private FurionPendingLedgerDocument? _document;

    /// <summary>
    /// 成功落盘计数
    /// </summary>
    private int _writeCount;

    /// <summary>
    /// 成功落盘次数
    /// </summary>
    internal int WriteCount => _writeCount;

    /// <summary>
    /// 台账文件暂时读不到的标记
    /// </summary>
    /// <remarks>
    /// 为真时本进程不写台账，原文件保持原样。
    /// </remarks>
    private bool _readUnavailable;

    /// <summary>
    /// 清理失败计数尚未落盘
    /// </summary>
    private volatile bool _cleanupFailureDirty;

    /// <summary>
    /// 上一次写入失败时保留的完整文档
    /// </summary>
    private FurionPendingLedgerDocument? _pendingWrite;

    /// <summary>
    /// 已清理但尚未写回台账的条目，键是插件标识，值是登记时刻
    /// </summary>
    private readonly Dictionary<string, DateTimeOffset> _pendingCleanupRemovals = new(StringComparer.Ordinal);

    /// <summary>
    /// 待移除清理条目的写回阈值，64 条
    /// </summary>
    private const int PendingCleanupRemovalFlushThreshold = 64;

    /// <summary>
    /// 获取待办台账的数据目录写锁
    /// </summary>
    /// <returns>目录写锁句柄，未获取时为空</returns>
    private IDisposable? AcquireDataLock() =>
        FurionDataDirectoryLock.AcquireWithin(Path.GetDirectoryName(_filePath)!, "pending ledger", _logger, s_dataLockWaitLimit);

    /// <summary>
    /// 数据目录锁等待上限，250 毫秒
    /// </summary>
    /// <remarks>
    /// 超时未拿到锁时不长时间阻塞调用方，写入按有界等待重试一次。
    /// </remarks>
    private static readonly TimeSpan s_dataLockWaitLimit = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// JSON 序列化选项
    /// </summary>
    /// <remarks>
    /// 非 ASCII 字符不转义，HTML 敏感字符仍转义。
    /// </remarks>
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    /// <summary>
    /// 初始化大脑待办清单
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟，默认空表示用系统时钟</param>
    /// <exception cref="ArgumentNullException">大脑配置、宿主环境或日志记录器为空时抛出</exception>
    public FurionPendingLedger(FurionOptions options, IHostEnvironment environment, ILogger<FurionPendingLedger> logger, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);
        _filePath = Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, "pending.json");
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 读取全部待重启操作
    /// </summary>
    /// <returns>待重启操作清单</returns>
    public IReadOnlyList<FurionPendingRestartInformation> GetRestarts()
    {
        lock (_sync)
        {
            var document = Load();
            return document is null ? [] : [.. document.Restarts.Select(entry => new FurionPendingRestartInformation(entry.PluginId, entry.Version, entry.Reason))];
        }
    }

    /// <summary>
    /// 登记待重启操作
    /// </summary>
    /// <remarks>
    /// 同一插件同一原因只保留最新一条，其他原因条目并存。
    /// 契约条目只在升级成功应用后清除。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="reason">操作原因标识</param>
    /// <param name="allowUnsigned">本次待重启升级是否已一次性放行未签名包，默认假</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    /// <exception cref="ArgumentException">任一参数为空或只含空白时抛出</exception>
    public void RegisterRestart(string pluginId, string version, string reason, bool allowUnsigned = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }
            document.Restarts.RemoveAll(entry => entry.PluginId == pluginId
                && string.Equals(entry.Reason, reason, StringComparison.Ordinal));
            document.Restarts.Add(new FurionPendingRestartEntry { PluginId = pluginId, Version = version, Reason = reason, AllowUnsigned = allowUnsigned });
            Save(document, dataLockHeld: dataLock is not null);
        }
    }

    /// <summary>
    /// 读取待重启升级是否放行未签名包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">操作原因标识</param>
    /// <returns>放行未签名包返回真</returns>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    /// <exception cref="ArgumentException">任一参数为空或只含空白时抛出</exception>
    public bool IsRestartAllowedUnsigned(string pluginId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        lock (_sync)
        {
            var document = Load();
            return document is not null && document.Restarts.Any(entry =>
                string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
                && string.Equals(entry.Reason, reason, StringComparison.Ordinal)
                && entry.AllowUnsigned);
        }
    }

    /// <summary>
    /// 按原因移除待重启操作
    /// </summary>
    /// <remarks>
    /// 只移除指定原因的条目，其他原因保留。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">操作原因标识</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    /// <exception cref="ArgumentException">任一参数为空或只含空白时抛出</exception>
    public void RemoveRestart(string pluginId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }
            if (document.Restarts.RemoveAll(entry => entry.PluginId == pluginId && string.Equals(entry.Reason, reason, StringComparison.Ordinal)) > 0)
            {
                Save(document, dataLockHeld: dataLock is not null);
            }
        }
    }

    /// <summary>
    /// 移除同一插件的多个待重启原因
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reasons">待移除的原因</param>
    /// <exception cref="ArgumentNullException">插件标识、待移除项清单或任一待移除项为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或任一待移除项为空或只含空白时抛出</exception>
    public void RemoveRestarts(string pluginId, params string[] reasons)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(reasons);
        foreach (var reason in reasons)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        }

        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }
            if (document.Restarts.RemoveAll(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
                    && reasons.Contains(entry.Reason, StringComparer.Ordinal)) > 0)
            {
                Save(document, dataLockHeld: dataLock is not null);
            }
        }
    }

    /// <summary>
    /// 清空全部待重启操作
    /// </summary>
    public void ClearRestarts()
    {
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }
            if (document.Restarts.Count > 0)
            {
                document.Restarts.Clear();
                Save(document, dataLockHeld: dataLock is not null);
            }
        }
    }

    /// <summary>
    /// 读取全部仍待物理清理且未放弃的插件标识
    /// </summary>
    /// <returns>待清理插件标识清单</returns>
    public IReadOnlyList<string> GetCleanups()
    {
        var document = LoadWithCleanupFailuresPersisted();
        if (document is null)
        {
            return [];
        }

        return [.. document.Cleanups.Where(static entry => !entry.Abandoned).Select(static entry => entry.PluginId)];
    }

    /// <summary>
    /// 读取全部仍待物理清理且未放弃的条目
    /// </summary>
    /// <returns>待清理条目清单</returns>
    public IReadOnlyList<(string PluginId, bool RemoveData, bool RemoveRecord)> GetCleanupEntries()
    {
        var document = LoadWithCleanupFailuresPersisted();
        if (document is null)
        {
            return [];
        }

        return [.. document.Cleanups.Where(static entry => !entry.Abandoned).Select(static entry => (entry.PluginId, entry.RemoveData, entry.RemoveRecord))];
    }

    /// <summary>
    /// 读取已放弃清理的条目
    /// </summary>
    /// <remarks>
    /// 同名插件重新登记后不再视为已放弃。
    /// </remarks>
    /// <returns>已放弃条目清单</returns>
    public IReadOnlyList<(string PluginId, int Attempts)> GetAbandonedCleanups()
    {
        lock (_sync)
        {
            var document = Load();
            return document is null ? [] : [.. document.Cleanups.Where(static entry => entry.Abandoned).Select(static entry => (entry.PluginId, entry.Attempts))];
        }
    }

    /// <summary>
    /// 读取待清理条目登记时刻
    /// </summary>
    /// <remarks>
    /// 调用方把空值按未知时刻处理。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>登记时刻，条目不存在或旧格式为空</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public DateTimeOffset? GetCleanupRegisteredAt(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            var document = Load();
            var entry = document?.Cleanups.FirstOrDefault(item => item.PluginId == pluginId);
            return entry is null || entry.RecordedAt == default ? null : entry.RecordedAt;
        }
    }

    /// <summary>
    /// 登记操作意图
    /// </summary>
    /// <remarks>
    /// 同名插件只保留最新一条。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="operation">操作类型</param>
    /// <param name="targetVersion">目标版本</param>
    /// <param name="backupId">升级备份标识，默认空</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    /// <exception cref="ArgumentException">任一参数为空或只含空白时抛出</exception>
    public void RegisterOperation(string pluginId, string operation, string targetVersion, string? backupId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetVersion);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }

            document.Operations.RemoveAll(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
            document.Operations.Add(new FurionPendingOperationEntry
            {
                PluginId = pluginId,
                Operation = operation,
                TargetVersion = targetVersion,
                BackupId = backupId,
                StartedAt = _timeProvider.GetUtcNow()
            });
            Save(document, dataLockHeld: dataLock is not null);
        }
    }

    /// <summary>
    /// 撤销操作意图
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void RemoveOperation(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }

            if (document.Operations.RemoveAll(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)) > 0)
            {
                Save(document, dataLockHeld: dataLock is not null);
            }
        }
    }

    /// <summary>
    /// 读取全部操作意图
    /// </summary>
    /// <returns>操作意图清单</returns>
    public IReadOnlyList<(string PluginId, string Operation, string TargetVersion, string? BackupId)> GetOperations()
    {
        lock (_sync)
        {
            var document = Load();
            return document is null
                ? []
                : [.. document.Operations.Select(static entry => (entry.PluginId, entry.Operation, entry.TargetVersion, entry.BackupId))];
        }
    }

    /// <summary>
    /// 清空全部操作意图
    /// </summary>
    public void ClearOperations()
    {
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document) || document.Operations.Count == 0)
            {
                return;
            }

            document.Operations.Clear();
            Save(document, dataLockHeld: dataLock is not null);
        }
    }

    /// <summary>
    /// 登记待清理插件
    /// </summary>
    /// <remarks>
    /// 同名条目合并删除标记并重置为活动条目。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="removeData">是否一并删除插件数据目录，默认假</param>
    /// <param name="removeRecord">是否一并删除持久化插件记录，默认假</param>
    /// <param name="clearRestarts">是否同时移除插件的卸载、禁用与升级待重启原因，默认假</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void RegisterCleanup(string pluginId, bool removeData = false, bool removeRecord = false, bool clearRestarts = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }
            var recordedAt = _timeProvider.GetUtcNow();
            var existing = document.Cleanups.FirstOrDefault(entry => entry.PluginId == pluginId);
            if (existing is null)
            {
                document.Cleanups.Add(new FurionPendingCleanupEntry { PluginId = pluginId, RemoveData = removeData, RemoveRecord = removeRecord, RecordedAt = recordedAt });
            }
            else
            {
                existing.RemoveData |= removeData;
                existing.RemoveRecord |= removeRecord;
                existing.RecordedAt = recordedAt;
                existing.Attempts = 0;
                existing.Abandoned = false;
            }

            if (clearRestarts)
            {
                document.Restarts.RemoveAll(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
                    && (string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonUnload, StringComparison.Ordinal)
                        || string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonDisable, StringComparison.Ordinal)
                        || string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonUpgrade, StringComparison.Ordinal)));
            }

            Save(document, dataLockHeld: dataLock is not null);
        }
    }

    /// <summary>
    /// 记录一次待清理删除失败并累加尝试次数
    /// </summary>
    /// <remarks>
    /// 落盘失败时留在内存，下次改写前重试。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>累加后的尝试次数，未记录时返回 0</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public int RecordCleanupFailure(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return 0;
            }

            var entry = document.Cleanups.FirstOrDefault(item => item.PluginId == pluginId && !item.Abandoned);
            if (entry is null)
            {
                return 0;
            }

            entry.Attempts++;
            _cleanupFailureDirty = true;
            Save(document, dataLockHeld: dataLock is not null);
            return entry.Attempts;
        }
    }

    /// <summary>
    /// 把待清理条目标记为放弃
    /// </summary>
    /// <remarks>
    /// 放弃后不再列出该标识，清扫停止重试。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="attempts">累计尝试次数</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void AbandonCleanup(string pluginId, int attempts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }
            var entry = document.Cleanups.FirstOrDefault(item => item.PluginId == pluginId);
            if (entry is null)
            {
                entry = new FurionPendingCleanupEntry { PluginId = pluginId };
                document.Cleanups.Add(entry);
            }

            entry.Attempts = attempts;
            entry.Abandoned = true;
            Save(document, dataLockHeld: dataLock is not null);
        }
    }

    /// <summary>
    /// 移除待清理插件，活动或已放弃条目一并撤销
    /// </summary>
    /// <remarks>
    /// 还有其他条目时，移除结果在下一次写回或刷新台账时落盘。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void RemoveCleanup(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }
            var removedEntry = document.Cleanups.FirstOrDefault(entry => entry.PluginId == pluginId);
            if (document.Cleanups.RemoveAll(entry => entry.PluginId == pluginId) > 0)
            {
                if (document.Cleanups.Count == 0 && document.Restarts.Count == 0 && document.Operations.Count == 0)
                {
                    DeleteEmptyFile(document, dataLock is not null);
                }
                else if (removedEntry is not null)
                {
                    _pendingCleanupRemovals[pluginId] = removedEntry.RecordedAt;
                    _document = document;
                    if (_pendingCleanupRemovals.Count >= PendingCleanupRemovalFlushThreshold)
                    {
                        Save(document, dataLockHeld: dataLock is not null);
                    }
                }
                else
                {
                    Save(document, dataLockHeld: dataLock is not null);
                }
            }
        }
    }

    /// <summary>
    /// 写回待落盘的清理移除结果
    /// </summary>
    public void FlushPendingCleanupRemovals()
    {
        lock (_sync)
        {
            if (_pendingCleanupRemovals.Count == 0)
            {
                return;
            }
        }

        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            if (_pendingCleanupRemovals.Count == 0)
            {
                return;
            }

            if (!TryLoadForMutation(dataLock is not null, out var document))
            {
                LogUnavailable();
                return;
            }

            if (document.Cleanups.Count == 0 && document.Restarts.Count == 0 && document.Operations.Count == 0)
            {
                DeleteEmptyFile(document, dataLock is not null);
            }
            else
            {
                Save(document, dataLockHeld: dataLock is not null);
            }
        }
    }

    /// <summary>
    /// 删除没有待办的台账文件
    /// </summary>
    /// <param name="document">空文档</param>
    /// <param name="dataLockHeld">调用方已获取数据目录写锁时为真</param>
    private void DeleteEmptyFile(FurionPendingLedgerDocument document, bool dataLockHeld)
    {
        if (_readUnavailable)
        {
            Save(document, dataLockHeld);
            return;
        }

        try
        {
            File.Delete(_filePath);
            _document = document;
            _pendingWrite = null;
            _cleanupFailureDirty = false;
            _pendingCleanupRemovals.Clear();
            _writeCount++;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Save(document, dataLockHeld);
        }
    }

    /// <summary>
    /// 读取清单文档，优先用进程缓存
    /// </summary>
    /// <returns>清单文档，暂时读不到时为空</returns>
    private FurionPendingLedgerDocument? Load()
    {
        if (_document is not null)
        {
            return _document;
        }

        return _document = LoadFromDisk();
    }

    /// <summary>
    /// 从磁盘读取清单文档
    /// </summary>
    /// <returns>清单文档，暂时读不到时为空</returns>
    private FurionPendingLedgerDocument? LoadFromDisk()
    {
        if (!File.Exists(_filePath))
        {
            _readUnavailable = false;
            return _document = new FurionPendingLedgerDocument();
        }

        try
        {
            var json = File.ReadAllText(_filePath);
            _readUnavailable = false;
            return _document = Normalize(FurionJsonSerializer.Deserialize<FurionPendingLedgerDocument>(json, s_jsonOptions) ?? new FurionPendingLedgerDocument());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _readUnavailable = true;
            _logger.LogError(ex, "Failed to read the pending ledger {Path}; the file is left untouched and the read is retried on the next access.", _filePath);
            return null;
        }
        catch (Exception ex) when (ex is FurionSerializationException or JsonException)
        {
            return QuarantineCorruptFile(ex) ? _document = new FurionPendingLedgerDocument() : null;
        }
    }

    /// <summary>
    /// 把文档里的显式 null 集合归位为空清单
    /// </summary>
    /// <param name="document">清单文档</param>
    /// <returns>集合均非空的清单文档</returns>
    private static FurionPendingLedgerDocument Normalize(FurionPendingLedgerDocument document)
    {
        document.Restarts ??= [];
        document.Cleanups ??= [];
        document.Operations ??= [];
        return document;
    }

    /// <summary>
    /// 把损坏的台账文件改名保留，供人工排查
    /// </summary>
    /// <param name="exception">读取失败的原因</param>
    /// <returns>改名成功返回真，失败返回假</returns>
    private bool QuarantineCorruptFile(Exception exception)
    {
        var invalidPath = _filePath + ".invalid";
        try
        {
            File.Move(_filePath, invalidPath, overwrite: true);
            _logger.LogError(exception, "The pending ledger {Path} is corrupt and was moved to {InvalidPath}; a new ledger is written from the in-memory view.", _filePath, invalidPath);
            return true;
        }
        catch (Exception moveException) when (moveException is IOException or UnauthorizedAccessException)
        {
            _readUnavailable = true;
            _logger.LogError(moveException, "The pending ledger {Path} is corrupt and could not be moved aside; this process leaves it untouched and retries on the next access.", _filePath);
            return false;
        }
    }

    /// <summary>
    /// 读取清单文档并返回是否可用
    /// </summary>
    /// <param name="document">读到的清单文档</param>
    /// <returns>读到返回真，暂时读不到返回假</returns>
    private bool TryLoad(out FurionPendingLedgerDocument document)
    {
        var loaded = Load();
        if (loaded is null)
        {
            document = null!;
            return false;
        }

        document = loaded;
        return true;
    }

    /// <summary>
    /// 改写前重新读取磁盘上的最新清单文档
    /// </summary>
    /// <param name="dataLockHeld">调用方已获取数据目录写锁时为真</param>
    /// <param name="document">最新的清单文档</param>
    /// <returns>拿到清单文档返回真，读不到返回假</returns>
    private bool TryLoadForMutation(bool dataLockHeld, out FurionPendingLedgerDocument document)
    {
        if (_pendingWrite is not null)
        {
            var retry = _pendingWrite;
            ApplyPendingCleanupRemovals(retry);
            Save(retry, dataLockHeld);
            if (_pendingWrite is not null)
            {
                document = retry;
                return true;
            }
        }

        var cached = _document;
        var fresh = LoadFromDisk();
        if (fresh is not null)
        {
            if (_cleanupFailureDirty && cached is not null)
            {
                MergeCleanupFailureState(fresh, cached);
            }

            ApplyPendingCleanupRemovals(fresh);
            _document = fresh;
        }

        return TryLoad(out document);
    }

    /// <summary>
    /// 从最新文档中移除已清理成功但尚未写回的条目
    /// </summary>
    /// <param name="document">最新文档</param>
    private void ApplyPendingCleanupRemovals(FurionPendingLedgerDocument document)
    {
        if (_pendingCleanupRemovals.Count == 0)
        {
            return;
        }

        document.Cleanups.RemoveAll(entry => _pendingCleanupRemovals.TryGetValue(entry.PluginId, out var recordedAt)
            && entry.RecordedAt == recordedAt);
    }

    /// <summary>
    /// 把尚未落盘的清理失败状态合并到最新文档
    /// </summary>
    /// <param name="fresh">磁盘上的最新文档</param>
    /// <param name="cached">进程内尚未落盘的文档</param>
    private static void MergeCleanupFailureState(FurionPendingLedgerDocument fresh, FurionPendingLedgerDocument cached)
    {
        foreach (var entry in cached.Cleanups)
        {
            var target = fresh.Cleanups.FirstOrDefault(item => string.Equals(item.PluginId, entry.PluginId, StringComparison.Ordinal));
            if (target is null)
            {
                continue;
            }

            target.Attempts = entry.Attempts;
            target.Abandoned = entry.Abandoned;
            target.RemoveData |= entry.RemoveData;
        }
    }

    /// <summary>
    /// 记录一次跳过写入的警告
    /// </summary>
    private void LogUnavailable() =>
        _logger.LogWarning("Skipped a pending ledger change because {Path} could not be read; the file is left untouched and the change is dropped for this call.", _filePath);

    /// <summary>
    /// 把累积的清理失败计数批量落盘
    /// </summary>
    /// <param name="document">当前台账文档</param>
    /// <param name="dataLockHeld">调用方已获取数据目录写锁时为真，默认假</param>
    private void PersistCleanupFailures(FurionPendingLedgerDocument document, bool dataLockHeld = false)
    {
        if (_cleanupFailureDirty)
        {
            Save(document, dataLockHeld);
        }
    }

    /// <summary>
    /// 读取文档并落盘未保存的清理计数
    /// </summary>
    /// <returns>台账文档，读取不可用时为空</returns>
    private FurionPendingLedgerDocument? LoadWithCleanupFailuresPersisted()
    {
        if (!_cleanupFailureDirty)
        {
            lock (_sync)
            {
                return Load();
            }
        }

        using var dataLock = AcquireDataLock();
        lock (_sync)
        {
            var document = Load();
            if (document is not null)
            {
                PersistCleanupFailures(document, dataLock is not null);
            }

            return document;
        }
    }

    /// <summary>
    /// 原子写入清单文档
    /// </summary>
    /// <param name="document">清单文档</param>
    /// <param name="dataLockHeld">调用方已获取数据目录写锁时为真，默认假</param>
    private void Save(FurionPendingLedgerDocument document, bool dataLockHeld = false)
    {
        if (_readUnavailable)
        {
            _logger.LogWarning("Skipped writing the pending ledger {Path} because it could not be read in this process; the file is left untouched.", _filePath);
            return;
        }

        var directory = Path.GetDirectoryName(_filePath)!;
        try
        {
            FurionAtomicFileWriter.Write(
                _filePath,
                new UTF8Encoding(false).GetBytes(FurionJsonSerializer.Serialize(document, s_jsonOptions)),
                "pending ledger",
                _logger,
                dataLockHeld ? null : directory);
            _document = document;
            _pendingWrite = null;
            _cleanupFailureDirty = false;
            _pendingCleanupRemovals.Clear();
            _writeCount++;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _document = document;
            _pendingWrite = document;
            _logger.LogError(ex, "Failed to write the pending ledger {Path}; the in-memory change is kept and retried before the next mutation.", _filePath);
        }
    }

    /// <summary>
    /// 待重启操作的一条记录
    /// </summary>
    /// <remarks>
    /// 只承载 JSON 读写，没有行为。
    /// </remarks>
    private sealed class FurionPendingRestartEntry
    {
        /// <summary>
        /// 插件标识，默认空
        /// </summary>
        public string PluginId { get; set; } = string.Empty;

        /// <summary>
        /// 插件版本，默认空
        /// </summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>
        /// 操作原因标识，默认空
        /// </summary>
        public string Reason { get; set; } = string.Empty;

        /// <summary>
        /// 本次待重启升级是否已一次性放行未签名包
        /// </summary>
        public bool AllowUnsigned { get; set; }
    }

    /// <summary>
    /// 清单文件反序列化后的整体结构
    /// </summary>
    /// <remarks>
    /// 只承载 JSON 读写，没有行为。
    /// </remarks>
    private sealed class FurionPendingLedgerDocument
    {
        /// <summary>
        /// 待重启操作清单，默认空
        /// </summary>
        public List<FurionPendingRestartEntry> Restarts { get; set; } = [];

        /// <summary>
        /// 待清理条目清单，含已放弃条目，默认空
        /// </summary>
        [JsonConverter(typeof(FurionPendingCleanupListConverter))]
        public List<FurionPendingCleanupEntry> Cleanups { get; set; } = [];

        /// <summary>
        /// 未完成的升级操作意图，默认空
        /// </summary>
        public List<FurionPendingOperationEntry> Operations { get; set; } = [];
    }

    /// <summary>
    /// 未完成的升级操作意图
    /// </summary>
    /// <remarks>
    /// 只承载 JSON 读写，没有行为。
    /// </remarks>
    private sealed class FurionPendingOperationEntry
    {
        /// <summary>
        /// 插件标识，默认空
        /// </summary>
        public string PluginId { get; set; } = string.Empty;

        /// <summary>
        /// 操作类型，默认空
        /// </summary>
        public string Operation { get; set; } = string.Empty;

        /// <summary>
        /// 目标版本，默认空
        /// </summary>
        public string TargetVersion { get; set; } = string.Empty;

        /// <summary>
        /// 升级备份标识，没有备份时为空
        /// </summary>
        public string? BackupId { get; set; }

        /// <summary>
        /// 意图登记时刻
        /// </summary>
        public DateTimeOffset StartedAt { get; set; }
    }
}
