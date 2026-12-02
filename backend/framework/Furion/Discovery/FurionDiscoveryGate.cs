// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 发现中枢的装载读写闸
/// </summary>
/// <remarks>
/// 来源装载可并行，声明登记独占。
/// 等待超过上限时放弃本次登记并返回空。
/// </remarks>
internal sealed class FurionDiscoveryGate
{
    /// <summary>
    /// 闸状态同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 等待共享闸的队列
    /// </summary>
    private readonly Queue<TaskCompletionSource<bool>> _sharedWaiters = new();

    /// <summary>
    /// 等待独占闸的队列
    /// </summary>
    private readonly Queue<TaskCompletionSource<bool>> _exclusiveWaiters = new();

    /// <summary>
    /// 当前持有共享闸的数量
    /// </summary>
    private int _activeShared;

    /// <summary>
    /// 当前是否持有独占闸
    /// </summary>
    private bool _activeExclusive;

    /// <summary>
    /// 是否已有等待中的独占请求
    /// </summary>
    private bool _exclusivePending;

    /// <summary>
    /// 取共享闸
    /// </summary>
    /// <param name="timeout">等待上限</param>
    /// <returns>持有凭据，等待超时为空</returns>
    public async Task<IDisposable?> AcquireSharedAsync(TimeSpan timeout)
    {
        TaskCompletionSource<bool> waiter;
        lock (_sync)
        {
            if (!_activeExclusive && !_exclusivePending && _sharedWaiters.Count == 0)
            {
                _activeShared++;
                return new Lease(this, true);
            }

            waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _sharedWaiters.Enqueue(waiter);
        }

        return await WaitAsync(waiter, timeout, _sharedWaiters, exclusive: false).ConfigureAwait(false) ? new Lease(this, true) : null;
    }

    /// <summary>
    /// 取独占闸
    /// </summary>
    /// <param name="timeout">等待上限</param>
    /// <returns>持有凭据，等待超时为空</returns>
    public async Task<IDisposable?> AcquireExclusiveAsync(TimeSpan timeout)
    {
        TaskCompletionSource<bool> waiter;
        lock (_sync)
        {
            if (!_activeExclusive && _activeShared == 0 && _exclusiveWaiters.Count == 0)
            {
                _activeExclusive = true;
                return new Lease(this, false);
            }

            _exclusivePending = true;
            waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _exclusiveWaiters.Enqueue(waiter);
        }

        return await WaitAsync(waiter, timeout, _exclusiveWaiters, exclusive: true).ConfigureAwait(false) ? new Lease(this, false) : null;
    }

    /// <summary>
    /// 等待凭据就绪，超时后取消等待项并移出队列
    /// </summary>
    /// <remarks>
    /// 超时与授权同时发生时授权优先。
    /// 取消失败说明等待项已被授权，调用方必须按取得凭据处理。
    /// </remarks>
    /// <param name="waiter">等待项</param>
    /// <param name="timeout">等待上限</param>
    /// <param name="queue">该等待项所属的队列</param>
    /// <param name="exclusive">是否为独占闸等待项</param>
    /// <returns>取得凭据返回真，超时返回假</returns>
    private async Task<bool> WaitAsync(TaskCompletionSource<bool> waiter, TimeSpan timeout, Queue<TaskCompletionSource<bool>> queue, bool exclusive)
    {
        try
        {
            return await waiter.Task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            if (!waiter.TrySetCanceled())
            {
                return true;
            }

            RemoveQueuedWaiter(queue, waiter, exclusive);
            return false;
        }
    }

    /// <summary>
    /// 把超时的等待项移出队列
    /// </summary>
    /// <param name="queue">等待项所属的队列</param>
    /// <param name="waiter">超时的等待项</param>
    /// <param name="exclusive">是否为独占闸等待项</param>
    private void RemoveQueuedWaiter(Queue<TaskCompletionSource<bool>> queue, TaskCompletionSource<bool> waiter, bool exclusive)
    {
        lock (_sync)
        {
            if (!queue.Contains(waiter))
            {
                return;
            }

            var remaining = queue.Where(item => !ReferenceEquals(item, waiter)).ToArray();
            queue.Clear();
            foreach (var item in remaining)
            {
                queue.Enqueue(item);
            }

            if (exclusive)
            {
                _exclusivePending = queue.Count > 0;
            }
        }
    }

    /// <summary>
    /// 释放共享闸
    /// </summary>
    private void ReleaseShared()
    {
        lock (_sync)
        {
            _activeShared--;
            if (_activeShared > 0)
            {
                return;
            }

            if (GrantExclusive())
            {
                return;
            }

            GrantShared();
        }
    }

    /// <summary>
    /// 释放独占闸
    /// </summary>
    private void ReleaseExclusive()
    {
        lock (_sync)
        {
            _activeExclusive = false;
            if (GrantExclusive())
            {
                return;
            }

            GrantShared();
        }
    }

    /// <summary>
    /// 让一个等待中的独占请求取得闸
    /// </summary>
    /// <returns>已让出返回真</returns>
    private bool GrantExclusive()
    {
        while (_exclusiveWaiters.Count > 0)
        {
            var waiter = _exclusiveWaiters.Dequeue();
            if (waiter.Task.IsCanceled)
            {
                continue;
            }

            _activeExclusive = true;
            _exclusivePending = _exclusiveWaiters.Count > 0;
            waiter.TrySetResult(true);
            return true;
        }

        _exclusivePending = false;
        return false;
    }

    /// <summary>
    /// 让等待中的共享请求取得闸
    /// </summary>
    private void GrantShared()
    {
        while (_sharedWaiters.Count > 0)
        {
            var waiter = _sharedWaiters.Dequeue();
            if (waiter.Task.IsCanceled)
            {
                continue;
            }

            _activeShared++;
            waiter.TrySetResult(true);
        }
    }

    /// <summary>
    /// 闸持有凭据，释放时归还
    /// </summary>
    /// <param name="owner">所属读写闸</param>
    /// <param name="shared">是否为共享闸凭据</param>
    private sealed class Lease(FurionDiscoveryGate owner, bool shared) : IDisposable
    {
        /// <summary>
        /// 是否已归还
        /// </summary>
        private int _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            if (shared)
            {
                owner.ReleaseShared();
            }
            else
            {
                owner.ReleaseExclusive();
            }
        }
    }
}
