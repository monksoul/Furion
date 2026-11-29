// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// 大脑数据目录的跨进程写锁
/// </summary>
/// <remarks>
/// 拿不到锁时记告警并放行。
/// 调用方必须用原子替换写文件，否则可能写出半个文件。
/// 拿到的锁句柄由调用方释放。
/// </remarks>
internal static class FurionDataDirectoryLock
{
    /// <summary>
    /// 锁文件名
    /// </summary>
    private const string LockFileName = ".furion-data.lock";

    /// <summary>
    /// 获取数据目录写锁
    /// </summary>
    /// <param name="directory">数据目录</param>
    /// <param name="purpose">写入用途，取锁告警会带上</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <returns>锁句柄，未获取时为空</returns>
    /// <exception cref="ArgumentNullException">目录为空时抛出</exception>
    /// <exception cref="ArgumentException">目录为空或只含空白时抛出</exception>
    public static IDisposable? Acquire(string directory, string purpose, ILogger? logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var path = Path.Combine(directory, LockFileName);
        try
        {
            Directory.CreateDirectory(directory);
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(exception, "The data directory lock {Path} could not be acquired for {Purpose}; the write proceeds with an atomic replacement.", path, purpose);
            return null;
        }
    }

    /// <summary>
    /// 在有界等待内获取数据目录写锁
    /// </summary>
    /// <remarks>
    /// 拿不到锁就同步阻塞等待，直到拿到锁或到达上限。
    /// 仍拿不到时返回空并记一次告警。
    /// </remarks>
    /// <param name="directory">数据目录</param>
    /// <param name="purpose">写入用途，取锁告警会带上</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="waitLimit">等待上限，非负</param>
    /// <returns>锁句柄，超过等待上限仍未获取时为空</returns>
    /// <exception cref="ArgumentNullException">目录为空时抛出</exception>
    /// <exception cref="ArgumentException">目录为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">等待上限为负数时抛出</exception>
    public static IDisposable? AcquireWithin(string directory, string purpose, ILogger? logger, TimeSpan waitLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfLessThan(waitLimit, TimeSpan.Zero);
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            var handle = Acquire(directory, purpose, logger: null);
            if (handle is not null)
            {
                return handle;
            }

            if (Stopwatch.GetElapsedTime(started) >= waitLimit)
            {
                break;
            }

            Thread.Sleep(s_pollInterval);
        }

        logger?.LogWarning(
            "The data directory lock {Path} could not be acquired for {Purpose} within {WaitLimit}; the write proceeds with an atomic replacement.",
            Path.Combine(directory, LockFileName),
            purpose,
            waitLimit);
        return null;
    }

    /// <summary>
    /// 等待锁的轮询间隔
    /// </summary>
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromMilliseconds(10);
}

