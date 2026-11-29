// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Threading.Channels;

namespace Furion.Watchdog;

/// <summary>
/// 看门狗观测事件的有界队列
/// </summary>
/// <remarks>
/// 超时、放弃与隔离事件入队即返回，不阻塞调用方。
/// 队列满时丢弃并计数。
/// </remarks>
internal static class FurionWatchdogObservationChannel
{
    /// <summary>
    /// 单次广播的等待上限
    /// </summary>
    private static readonly TimeSpan s_publishTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 待广播事件容量
    /// </summary>
    internal const int Capacity = 256;

    /// <summary>
    /// 待广播事件队列
    /// </summary>
    private static readonly Channel<Func<Task>> s_queue = Channel.CreateBounded<Func<Task>>(
        new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
        });

    /// <summary>
    /// 消费者是否已启动
    /// </summary>
    private static int s_started;

    /// <summary>
    /// 已丢弃事件数
    /// </summary>
    private static int s_dropped;

    /// <summary>
    /// 已送达事件数
    /// </summary>
    private static int s_delivered;

    /// <summary>
    /// 广播失败事件数
    /// </summary>
    private static int s_failed;

    /// <summary>
    /// 取观测通道的计数快照
    /// </summary>
    /// <returns>丢弃、送达与失败计数</returns>
    internal static FurionWatchdogObservationChannelSnapshot Snapshot() => new(
        Volatile.Read(ref s_dropped),
        Volatile.Read(ref s_delivered),
        Volatile.Read(ref s_failed));

    /// <summary>
    /// 把一次广播排进队列，不等待广播完成
    /// </summary>
    /// <param name="publish">广播动作，稍后执行</param>
    internal static void Enqueue(Func<Task> publish)
    {
        EnsureStarted();
        if (!s_queue.Writer.TryWrite(publish))
        {
            Interlocked.Increment(ref s_dropped);
        }
    }

    /// <summary>
    /// 确保后台消费者已启动
    /// </summary>
    private static void EnsureStarted()
    {
        if (Interlocked.Exchange(ref s_started, 1) == 0)
        {
            _ = Task.Run(ConsumeAsync);
        }
    }

    /// <summary>
    /// 后台依序广播队列中的事件
    /// </summary>
    private static async Task ConsumeAsync()
    {
        await foreach (var publish in s_queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                await publish().WaitAsync(s_publishTimeout).ConfigureAwait(false);
                Interlocked.Increment(ref s_delivered);
            }
            catch (Exception)
            {
                Interlocked.Increment(ref s_failed);
            }
        }
    }
}

/// <summary>
/// 看门狗观测通道的计数快照
/// </summary>
/// <param name="Dropped">队列满丢弃的事件数</param>
/// <param name="Delivered">已送达的事件数</param>
/// <param name="Failed">广播失败的事件数</param>
internal readonly record struct FurionWatchdogObservationChannelSnapshot(long Dropped, long Delivered, long Failed);
