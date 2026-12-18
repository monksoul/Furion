// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;

namespace Furion.Plugins.Storage;

/// <summary>
/// 文件系统插件存储，把插件文件放进磁盘目录
/// </summary>
/// <remarks>
/// 解压后总字节上限是包大小上限的十倍，超过即判定包非法。
/// </remarks>
internal sealed class FurionFileSystemPluginStorage : IFurionPluginStorage, IFurionPluginBackupProbe
{
    /// <summary>
    /// 插件安装根目录
    /// </summary>
    private readonly string _root;

    /// <summary>
    /// 回滚备份根目录
    /// </summary>
    private readonly string _backupRoot;

    /// <summary>
    /// 待重启升级根目录
    /// </summary>
    private readonly string _pendingUpgradeRoot;

    /// <summary>
    /// 解包总量字节上限
    /// </summary>
    private readonly long _maxExtractedBytes;

    /// <summary>
    /// 已通知过保留的备份目录名
    /// </summary>
    private readonly HashSet<string> _reportedPreservedBackups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 保留通知集合同步锁
    /// </summary>
    private readonly Lock _reportedPreservedBackupsLock = new();

    /// <summary>
    /// 备份标识里插件标识与随机后缀的分隔符
    /// </summary>
    private const char BackupIdOwnerSeparator = '.';

    /// <summary>
    /// 已提交事务的备份清理标记后缀
    /// </summary>
    private const string BackupCommitMarkerSuffix = ".committed";

    /// <summary>
    /// 初始化文件系统插件存储
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <exception cref="ArgumentNullException">大脑配置或宿主环境为空时抛出</exception>
    public FurionFileSystemPluginStorage(FurionOptions options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        _root = Path.Combine(environment.ContentRootPath, options.PluginHost.InstallDirectory);
        _backupRoot = Path.Combine(_root, ".backup");
        _pendingUpgradeRoot = Path.Combine(_root, ".pending-upgrade");
        _maxExtractedBytes = options.PluginHost.MaxPackageSizeBytes > long.MaxValue / 10
            ? long.MaxValue
            : options.PluginHost.MaxPackageSizeBytes * 10;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">已知插件标识集合为空时抛出</exception>
    public FurionStorageSweepResult SweepOrphanInstalls(IReadOnlySet<string> knownPluginIds)
    {
        ArgumentNullException.ThrowIfNull(knownPluginIds);
        var swept = 0;
        var skipped = 0;
        var unmanifested = 0;
        if (!Directory.Exists(_root))
        {
            return new FurionStorageSweepResult(swept, skipped, Unmanifested: unmanifested);
        }

        foreach (var directory in Directory.EnumerateDirectories(_root, "*", SearchOption.TopDirectoryOnly))
        {
            var pluginId = Path.GetFileName(directory);
            if (string.IsNullOrEmpty(pluginId) || pluginId[0] == '.')
            {
                continue;
            }

            if (knownPluginIds.Contains(pluginId))
            {
                continue;
            }

            if (!File.Exists(Path.Combine(directory, FurionDefaults.ManifestFileName)))
            {
                skipped++;
                unmanifested++;
                continue;
            }

            if (TryDeleteDirectory(directory))
            {
                swept++;
            }
            else
            {
                skipped++;
            }
        }

        return new FurionStorageSweepResult(swept, skipped, Unmanifested: unmanifested);
    }

    /// <summary>
    /// 判断备份是否属于升级崩溃窗口而需要保留
    /// </summary>
    /// <remarks>
    /// 归属无法解析、已安装记录缺失、备份清单读不出来时保留。
    /// 安装目录缺失时保留备份。
    /// 备份清单缺失按删除残留清理，版本不一致时保留，一致时按已完成升级的残留清理。
    /// </remarks>
    /// <param name="directory">备份目录</param>
    /// <param name="owner">备份归属插件标识，无法解析时为空</param>
    /// <param name="installedVersions">已安装记录里的插件版本</param>
    /// <returns>需要保留返回真</returns>
    private bool ShouldPreserveCrashWindowBackup(string directory, string? owner, IReadOnlyDictionary<string, string> installedVersions)
    {
        if (owner is null || !installedVersions.TryGetValue(owner, out var installedVersion))
        {
            return true;
        }

        var manifestPath = Path.Combine(directory, FurionDefaults.ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            return false;
        }

        if (!File.Exists(Path.Combine(_root, owner, FurionDefaults.ManifestFileName)))
        {
            return true;
        }

        try
        {
            var manifest = FurionPluginManifestParser.Parse(File.ReadAllText(manifestPath));
            return !string.Equals(manifest.Version, installedVersion, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FurionPluginPackageException)
        {
            return true;
        }
    }

    /// <summary>
    /// 记录保留备份的首次通知
    /// </summary>
    /// <param name="backupName">备份目录名</param>
    /// <returns>首次记录返回真</returns>
    private bool RememberPreservedBackup(string backupName)
    {
        lock (_reportedPreservedBackupsLock)
        {
            return _reportedPreservedBackups.Add(backupName);
        }
    }

    /// <summary>
    /// 清理已消失备份的通知记录
    /// </summary>
    /// <param name="existingBackups">仍保留的备份目录名</param>
    private void PrunePreservedBackupReports(IReadOnlySet<string> existingBackups)
    {
        lock (_reportedPreservedBackupsLock)
        {
            _reportedPreservedBackups.RemoveWhere(name => !existingBackups.Contains(name));
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">仍待应用升级的插件标识集合为空时抛出</exception>
    public FurionStorageSweepResult SweepUpgradeResidue(IReadOnlySet<string> retainedUpgradePluginIds, IReadOnlyDictionary<string, string>? installedVersions = null, Action<string>? onPreservedBackup = null)
    {
        ArgumentNullException.ThrowIfNull(retainedUpgradePluginIds);
        var swept = 0;
        var skipped = 0;
        var preserved = 0;
        var currentPreservedBackups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(_backupRoot))
        {
            foreach (var directory in Directory.EnumerateDirectories(_backupRoot, "*", SearchOption.TopDirectoryOnly))
            {
                var owner = ResolveBackupOwner(Path.GetFileName(directory));
                if (owner is not null && retainedUpgradePluginIds.Contains(owner))
                {
                    continue;
                }

                if (installedVersions is not null && ShouldPreserveCrashWindowBackup(directory, owner, installedVersions))
                {
                    var backupName = Path.GetFileName(directory);
                    preserved++;
                    currentPreservedBackups.Add(backupName);
                    if (RememberPreservedBackup(backupName))
                    {
                        onPreservedBackup?.Invoke(owner ?? backupName);
                    }

                    continue;
                }

                if (installedVersions is not null)
                {
                    if (TryPurgeStaleBackup(directory))
                    {
                        swept++;
                    }
                    else
                    {
                        skipped++;
                    }

                    continue;
                }

                if (TryDeleteDirectory(directory))
                {
                    swept++;
                }
                else
                {
                    skipped++;
                }
            }

            TryDeleteEmptyBackupRoot();
        }

        PrunePreservedBackupReports(currentPreservedBackups);

        if (!Directory.Exists(_root))
        {
            return new FurionStorageSweepResult(swept, skipped, preserved);
        }

        foreach (var directory in Directory.EnumerateDirectories(_root, ".stage-*", SearchOption.TopDirectoryOnly))
        {
            if (TryDeleteDirectory(directory))
            {
                swept++;
            }
            else
            {
                skipped++;
            }
        }

        if (Directory.Exists(_pendingUpgradeRoot))
        {
            foreach (var directory in Directory.EnumerateDirectories(_pendingUpgradeRoot, "*",
                         SearchOption.TopDirectoryOnly))
            {
                var pluginId = Path.GetFileName(directory);
                if (retainedUpgradePluginIds.Contains(pluginId))
                {
                    continue;
                }

                if (TryDeleteDirectory(directory))
                {
                    swept++;
                }
                else
                {
                    skipped++;
                }
            }

            TryDeleteEmptyPendingUpgradeRoot();
        }

        return new FurionStorageSweepResult(swept, skipped, preserved);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空、只含空白或格式非法时抛出</exception>
    public string GetInstallPath(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return !FurionPluginIds.IsValid(pluginId)
            ? throw new ArgumentException($"Invalid plugin id '{pluginId}'.", nameof(pluginId))
            : Path.Combine(_root, pluginId);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">包流或插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空、只含空白或格式非法时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包非法或目标目录被占用时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        var destination = GetInstallPath(pluginId);
        var startPosition = package.CanSeek ? package.Position : 0L;
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            var staging = Path.Combine(_root, ".stage-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(_root);
                FurionPluginPackageReader.ExtractTo(package, staging, _maxExtractedBytes, cancellationToken);

                if (Directory.Exists(destination))
                {
                    Directory.Delete(destination, recursive: true);
                }

                Directory.Move(staging, destination);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDeleteDirectory(staging);
                if (attempt >= maxAttempts || !package.CanSeek)
                {
                    throw FurionPluginPackageException.InvalidPackage(
                        "Failed to stage plugin files; a previous installation may still be locked by the running host: " +
                        FurionFailureDiagnostics.Describe(ex));
                }

                package.Position = startPosition;
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                TryDeleteDirectory(staging);
                throw;
            }
        }
    }

    /// <summary>
    /// 删除目录，占用时有限次重试
    /// </summary>
    /// <param name="path">目录路径</param>
    /// <exception cref="IOException">目录持续被占用时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">目录持续不可写时抛出</exception>
    private static void DeleteDirectoryWithRetries(string path)
    {
        const int attempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }

                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < attempts)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(100 * attempt));
            }
        }
    }

    /// <summary>
    /// 异步删除目录，占用时有限次重试
    /// </summary>
    /// <param name="path">目录路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="IOException">目录持续被占用时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">目录持续不可写时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private static async Task DeleteDirectoryWithRetriesAsync(string path, CancellationToken cancellationToken)
    {
        const int attempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }

                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < attempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 尽力删除目录
    /// </summary>
    /// <param name="path">目录路径</param>
    /// <returns>删除成功或目录本就不存在返回真</returns>
    private static bool TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 清理升级残留备份
    /// </summary>
    /// <remarks>
    /// 删除失败的文件留到下一次清扫。
    /// 目录未能完全删除时返回假。
    /// </remarks>
    /// <param name="directory">备份目录</param>
    /// <returns>目录已完全删除返回真</returns>
    private static bool TryPurgeStaleBackup(string directory)
    {
        if (TryDeleteDirectory(directory))
        {
            return true;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            foreach (var child in Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories)
                         .OrderByDescending(static path => path.Length))
            {
                TryDeleteDirectory(child);
            }

            return TryDeleteDirectory(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
    {
        var directory = GetInstallPath(pluginId);
        await DeleteDirectoryWithRetriesAsync(directory, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public string? Backup(string pluginId)
    {
        var directory = GetInstallPath(pluginId);
        if (!Directory.Exists(directory))
        {
            return null;
        }

        Directory.CreateDirectory(_backupRoot);
        var backupId = CreateBackupId(pluginId);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Move(directory, Path.Combine(_backupRoot, backupId));
                break;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(50);
            }
        }

        return backupId;
    }

    /// <inheritdoc />
    public bool TryRestoreLatestBackup(string pluginId, string? expectedVersion = null)
    {
        if (!FurionPluginIds.IsValid(pluginId) || !Directory.Exists(_backupRoot))
        {
            return false;
        }

        try
        {
            var prefix = pluginId + ".";
            var candidate = Directory.EnumerateDirectories(_backupRoot, prefix + "*", SearchOption.TopDirectoryOnly)
                .Where(directory => File.Exists(Path.Combine(directory, FurionDefaults.ManifestFileName)))
                .Where(directory => expectedVersion is null || MatchesBackupVersion(directory, expectedVersion))
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (candidate is null)
            {
                return false;
            }

            var target = GetInstallPath(pluginId);
            DeleteDirectoryWithRetries(target);
            Directory.Move(candidate, target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 备份清单版本一致性
    /// </summary>
    /// <param name="directory">备份目录</param>
    /// <param name="expectedVersion">期望版本</param>
    /// <returns>一致返回真，清单读不出来时返回假</returns>
    private static bool MatchesBackupVersion(string directory, string expectedVersion)
    {
        try
        {
            var manifestPath = Path.Combine(directory, FurionDefaults.ManifestFileName);
            return string.Equals(FurionPluginManifestParser.Parse(File.ReadAllText(manifestPath)).Version, expectedVersion, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FurionPluginPackageException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void RestoreBackup(string pluginId, string? backupId)
    {
        if (backupId is null)
        {
            return;
        }

        var backupPath = GetBackupPath(backupId);
        if (!Directory.Exists(backupPath))
        {
            return;
        }

        var target = GetInstallPath(pluginId);
        DeleteDirectoryWithRetries(target);
        Directory.Move(backupPath, target);
    }

    /// <inheritdoc />
    public void DiscardBackup(string? backupId)
    {
        if (backupId is null)
        {
            return;
        }

        DeleteDirectoryWithRetries(GetBackupPath(backupId));
        TryDeleteEmptyBackupRoot();
    }

    /// <inheritdoc />
    public void MarkBackupCommitted(string backupId)
    {
        var markerPath = GetBackupCommitMarkerPath(backupId);
        Directory.CreateDirectory(_backupRoot);
        File.WriteAllText(markerPath, string.Empty, new UTF8Encoding(false));
    }

    /// <inheritdoc />
    public bool TryPurgeBackup(string backupId)
    {
        var backupPath = GetBackupPath(backupId);
        var markerPath = GetBackupCommitMarkerPath(backupId);
        var purged = !Directory.Exists(backupPath) || TryPurgeStaleBackup(backupPath);
        if (purged)
        {
            TryDeleteFile(markerPath);
        }

        TryDeleteEmptyBackupRoot();
        return purged;
    }

    /// <inheritdoc />
    public FurionStorageSweepResult SweepCommittedBackups()
    {
        if (!Directory.Exists(_backupRoot))
        {
            return new FurionStorageSweepResult(0, 0);
        }

        var swept = 0;
        var skipped = 0;
        foreach (var markerPath in Directory.EnumerateFiles(_backupRoot, "*" + BackupCommitMarkerSuffix, SearchOption.TopDirectoryOnly))
        {
            var fileName = Path.GetFileName(markerPath);
            var backupId = fileName[..^BackupCommitMarkerSuffix.Length];
            if (string.IsNullOrWhiteSpace(backupId))
            {
                TryDeleteFile(markerPath);
                continue;
            }

            var backupPath = Path.Combine(_backupRoot, backupId);
            if (!Directory.Exists(backupPath))
            {
                TryDeleteFile(markerPath);
                continue;
            }

            if (TryPurgeStaleBackup(backupPath))
            {
                TryDeleteFile(markerPath);
                swept++;
            }
            else
            {
                skipped++;
            }
        }

        TryDeleteEmptyBackupRoot();
        return new FurionStorageSweepResult(swept, skipped);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 读取目录失败时返回假。
    /// </remarks>
    public bool HasBackup(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (!Directory.Exists(_backupRoot))
        {
            return false;
        }

        try
        {
            var prefix = pluginId + BackupIdOwnerSeparator;
            return Directory.EnumerateDirectories(_backupRoot)
                .Any(directory => Path.GetFileName(directory).StartsWith(prefix, StringComparison.Ordinal));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void HoldInstalledForPendingUpgrade(string pluginId)
    {
        var installed = GetInstallPath(pluginId);
        if (!Directory.Exists(installed))
        {
            return;
        }

        var pending = GetPendingUpgradePath(pluginId);
        DeleteDirectoryWithRetries(pending);
        Directory.CreateDirectory(_pendingUpgradeRoot);
        Directory.Move(installed, pending);
    }

    /// <inheritdoc />
    public string? ApplyPendingUpgrade(string pluginId)
    {
        var pending = GetPendingUpgradePath(pluginId);
        if (!Directory.Exists(pending))
        {
            return null;
        }

        var backupId = Backup(pluginId);
        var installed = GetInstallPath(pluginId);
        Directory.CreateDirectory(_root);
        Directory.Move(pending, installed);
        TryDeleteEmptyPendingUpgradeRoot();
        return backupId;
    }

    /// <inheritdoc />
    public void DiscardPendingUpgrade(string pluginId)
    {
        var pending = GetPendingUpgradePath(pluginId);
        if (Directory.Exists(pending))
        {
            DeleteDirectoryWithRetries(pending);
        }

        TryDeleteEmptyPendingUpgradeRoot();
    }

    /// <inheritdoc />
    public bool PendingUpgradeExists(string pluginId) => Directory.Exists(GetPendingUpgradePath(pluginId));

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空、只含空白或格式非法时抛出</exception>
    public string GetPendingUpgradePath(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return !FurionPluginIds.IsValid(pluginId)
            ? throw new ArgumentException($"Invalid plugin id '{pluginId}'.", nameof(pluginId))
            : Path.Combine(_pendingUpgradeRoot, pluginId);
    }

    /// <summary>
    /// 删除已空的回滚备份根目录
    /// </summary>
    private void TryDeleteEmptyBackupRoot()
    {
        TryDeleteEmptyRoot(_backupRoot);
    }

    /// <summary>
    /// 拼出带归属插件的备份标识
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>备份标识</returns>
    private static string CreateBackupId(string pluginId) =>
        pluginId + BackupIdOwnerSeparator + Guid.NewGuid().ToString("N");

    /// <summary>
    /// 把备份标识解析为备份目录
    /// </summary>
    /// <remarks>
    /// 备份标识只接受单个名字，不接受路径分隔符。
    /// 解析结果必须落在备份根目录内。
    /// </remarks>
    /// <param name="backupId">备份标识</param>
    /// <returns>备份目录绝对路径</returns>
    /// <exception cref="ArgumentNullException">备份标识为空时抛出</exception>
    /// <exception cref="ArgumentException">备份标识为空、含分隔符或上级目录记号时抛出</exception>
    private string GetBackupPath(string backupId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupId);
        if (backupId.Contains(Path.DirectorySeparatorChar)
            || backupId.Contains(Path.AltDirectorySeparatorChar)
            || !FurionPluginPaths.IsSafeRelativePath(backupId))
        {
            throw new ArgumentException($"Invalid backup id '{backupId}'.", nameof(backupId));
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_backupRoot));
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(root, backupId)));
        return !FurionPluginPaths.IsWithin(root, path)
            ? throw new ArgumentException($"Invalid backup id '{backupId}'.", nameof(backupId))
            : path;
    }

    /// <summary>
    /// 获取已提交事务的备份清理标记路径
    /// </summary>
    /// <param name="backupId">备份标识</param>
    /// <returns>清理标记绝对路径</returns>
    private string GetBackupCommitMarkerPath(string backupId) =>
        GetBackupPath(backupId) + BackupCommitMarkerSuffix;

    /// <summary>
    /// 尽力删除文件
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <returns>删除成功或文件本就不存在返回真</returns>
    private static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 读取备份标识归属的插件标识
    /// </summary>
    /// <param name="backupId">备份标识</param>
    /// <returns>归属插件标识，分隔符缺失或在开头时为空</returns>
    private static string? ResolveBackupOwner(string backupId)
    {
        var separator = backupId.LastIndexOf(BackupIdOwnerSeparator);
        return separator > 0 ? backupId[..separator] : null;
    }

    /// <summary>
    /// 删除已空的待重启升级根目录
    /// </summary>
    private void TryDeleteEmptyPendingUpgradeRoot()
    {
        TryDeleteEmptyRoot(_pendingUpgradeRoot);
    }

    /// <summary>
    /// 删除已空的根目录
    /// </summary>
    /// <param name="path">目录路径</param>
    private static void TryDeleteEmptyRoot(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
