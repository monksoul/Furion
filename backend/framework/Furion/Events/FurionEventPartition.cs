// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 一个有序分区的投递队列
/// </summary>
/// <remarks>
/// 同一分区内逐个投递，前一个事件失败不影响后续事件。
/// 不同分区之间互不等待。
/// 排队深度达到上限时按 <c>event.partition_full</c> 抛出。
/// </remarks>
/// <param name="key">分区键</param>
/// <param name="pluginId">归属插件标识</param>
/// <param name="maxDepth">投递深度上界</param>
internal sealed class FurionEventPartition(string key, string pluginId, int maxDepth)
{
    /// <summary>
    /// 尾链与投递计数锁
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// 分区尾链
    /// </summary>
    private Task _tail = Task.CompletedTask;

    /// <summary>
    /// 投递深度
    /// </summary>
    private int _pending;

    /// <summary>
    /// 是否已退休
    /// </summary>
    private bool _retired;

    /// <summary>
    /// 归属插件标识
    /// </summary>
    public string PluginId { get; } = pluginId;

    /// <summary>
    /// 投递深度
    /// </summary>
    public int Pending => Volatile.Read(ref _pending);

    /// <summary>
    /// 尝试入队投递
    /// </summary>
    /// <remarks>
    /// 返回假时调用方重建分区。
    /// </remarks>
    /// <param name="work">投递动作</param>
    /// <param name="delivery">投递任务，未入队时为已完成任务</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>入队成功返回真，分区已退休返回假</returns>
    /// <exception cref="ArgumentNullException">投递动作为空时抛出</exception>
    /// <exception cref="FurionEventException">投递深度达到上界时抛出</exception>
    public bool TryEnqueue(Func<CancellationToken, Task> work, out Task delivery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        Task previous;
        TaskCompletionSource completion;
        lock (_gate)
        {
            if (_retired)
            {
                delivery = Task.CompletedTask;
                return false;
            }

            if (_pending >= maxDepth)
            {
                throw FurionEventException.PartitionFull(key, maxDepth);
            }

            _pending++;
            previous = _tail;
            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _tail = completion.Task;
        }

        delivery = DeliverAsync(previous, completion, work, cancellationToken);
        return true;
    }

    /// <summary>
    /// 尝试退休
    /// </summary>
    /// <returns>退休成功返回真，已退休或在飞时返回假</returns>
    public bool TryRetire()
    {
        lock (_gate)
        {
            if (_pending != 0 || _retired)
            {
                return false;
            }

            _retired = true;
            return true;
        }
    }

    /// <summary>
    /// 串行投递
    /// </summary>
    /// <param name="previous">前一个事件的完成信号</param>
    /// <param name="completion">本事件的完成信号</param>
    /// <param name="work">投递动作</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task DeliverAsync(Task previous, TaskCompletionSource completion, Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        try
        {
            await previous;
            await work(cancellationToken);
        }
        finally
        {
            lock (_gate)
            {
                _pending--;
            }

            completion.TrySetResult();
        }
    }
}
