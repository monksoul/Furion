// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// 数据目录内文件的原子替换写入器
/// </summary>
/// <remarks>
/// 拿不到数据目录锁时最多等 250 毫秒，继续写并记告警。
/// 目标文件只会出现旧内容或新内容，不会读到写了一半的文件。
/// </remarks>
internal static class FurionAtomicFileWriter
{
    /// <summary>
    /// 数据目录锁的有界等待上限
    /// </summary>
    private static readonly TimeSpan s_lockWaitLimit = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// 临时后缀
    /// </summary>
    private const string TemporarySuffix = ".tmp";

    /// <summary>
    /// 替换时的尝试次数
    /// </summary>
    private const int ReplaceAttempts = 4;

    /// <summary>
    /// 异步原子写入字节内容
    /// </summary>
    /// <param name="path">目标文件路径</param>
    /// <param name="content">内容</param>
    /// <param name="purpose">写入用途，取锁告警会带上</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="dataDirectory">需要取锁的数据目录，空时不取锁</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">路径或用途为空时抛出</exception>
    /// <exception cref="ArgumentException">路径或用途为空或只含空白时抛出</exception>
    /// <exception cref="IOException">写入或替换文件失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">目标文件没有写入权限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task WriteAsync(string path, ReadOnlyMemory<byte> content, string purpose, ILogger? logger,
        string? dataDirectory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        using var dataLock = AcquireLock(dataDirectory, purpose, logger);
        var tempPath = BuildTemporaryPath(path);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var stream = CreateStream(tempPath))
            {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            await ReplaceAsync(tempPath, path, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    /// <summary>
    /// 同步原子写入字节内容
    /// </summary>
    /// <param name="path">目标文件路径</param>
    /// <param name="content">内容</param>
    /// <param name="purpose">写入用途，取锁告警会带上</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="dataDirectory">需要取锁的数据目录，空时不取锁</param>
    /// <exception cref="ArgumentNullException">路径或用途为空时抛出</exception>
    /// <exception cref="ArgumentException">路径或用途为空或只含空白时抛出</exception>
    /// <exception cref="IOException">写入或替换文件失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">目标文件没有写入权限时抛出</exception>
    public static void Write(string path, ReadOnlyMemory<byte> content, string purpose, ILogger? logger,
        string? dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        using var dataLock = AcquireLock(dataDirectory, purpose, logger);
        var tempPath = BuildTemporaryPath(path);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = CreateStream(tempPath))
            {
                stream.Write(content.Span);
                stream.Flush(flushToDisk: true);
            }

            Replace(tempPath, path);
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    /// <summary>
    /// 异步原子写入文本内容
    /// </summary>
    /// <param name="path">目标文件路径</param>
    /// <param name="content">文本内容，UTF-8 无 BOM</param>
    /// <param name="purpose">写入用途，取锁告警会带上</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="dataDirectory">需要取锁的数据目录，空时不取锁</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static Task WriteTextAsync(string path, string content, string purpose, ILogger? logger,
        string? dataDirectory, CancellationToken cancellationToken) =>
        WriteAsync(path, new UTF8Encoding(false).GetBytes(content), purpose, logger, dataDirectory, cancellationToken);

    /// <summary>
    /// 清理目录下陈旧的临时文件
    /// </summary>
    /// <remarks>
    /// 只删除超过保留时长的临时文件。
    /// 删除失败只记录日志，不抛出。
    /// </remarks>
    /// <param name="directory">目标目录</param>
    /// <param name="minimumAge">最小保留时长</param>
    /// <param name="timeProvider">时钟，决定当前时间</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <exception cref="ArgumentNullException">时钟为空时抛出</exception>
    public static void CleanStaleTemporaryFiles(string directory, TimeSpan minimumAge, TimeProvider timeProvider, ILogger? logger)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (!Directory.Exists(directory))
        {
            return;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*" + TemporarySuffix, SearchOption.AllDirectories))
            {
                try
                {
                    if (timeProvider.GetUtcNow().UtcDateTime - File.GetLastWriteTimeUtc(file) < minimumAge)
                    {
                        continue;
                    }

                    File.Delete(file);
                    logger?.LogDebug("Removed a stale atomic write temporary file {File}.", file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger?.LogDebug(ex, "Could not remove the stale atomic write temporary file {File}.", file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogDebug(ex, "Could not enumerate the atomic write temporary files under {Directory}.", directory);
        }
    }

    /// <summary>
    /// 生成唯一临时文件路径
    /// </summary>
    /// <param name="path">目标文件路径</param>
    /// <returns>临时文件路径</returns>
    private static string BuildTemporaryPath(string path) => path + "." + Guid.NewGuid().ToString("N") + TemporarySuffix;

    /// <summary>
    /// 创建写穿文件流
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <returns>文件流</returns>
    private static FileStream CreateStream(string path) =>
        new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);

    /// <summary>
    /// 按需获取数据目录写锁
    /// </summary>
    /// <param name="dataDirectory">数据目录，空时不取锁</param>
    /// <param name="purpose">写入用途</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>锁句柄，未取锁时为空</returns>
    private static IDisposable? AcquireLock(string? dataDirectory, string purpose, ILogger? logger) =>
        string.IsNullOrWhiteSpace(dataDirectory)
            ? null
            : FurionDataDirectoryLock.AcquireWithin(dataDirectory, purpose, logger, s_lockWaitLimit);

    /// <summary>
    /// 异步替换目标文件，冲突时有限次重试
    /// </summary>
    /// <param name="tempPath">临时文件</param>
    /// <param name="path">目标文件</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task ReplaceAsync(string tempPath, string path, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(tempPath, path, overwrite: true);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < ReplaceAttempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 同步替换目标文件，冲突时有限次重试
    /// </summary>
    /// <param name="tempPath">临时文件</param>
    /// <param name="path">目标文件</param>
    private static void Replace(string tempPath, string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(tempPath, path, overwrite: true);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < ReplaceAttempts)
            {
                Thread.Sleep(25 * attempt);
            }
        }
    }

    /// <summary>
    /// 尽力删除临时文件
    /// </summary>
    /// <param name="tempPath">临时文件路径</param>
    private static void TryDelete(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ = ex;
        }
    }
}
