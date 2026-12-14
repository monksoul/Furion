// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心变更门控
/// </summary>
/// <remarks>
/// 管理操作串行执行，重入直接抛出异常。
/// 等待上限默认 180 秒，可由调用方指定。
/// </remarks>
internal sealed class FurionPluginGateCoordinator
{
    /// <summary>
    /// 变更门控默认等待上限，180 秒
    /// </summary>
    private static readonly TimeSpan s_changeGateWaitTimeout = TimeSpan.FromSeconds(180);

    /// <summary>
    /// 变更串行锁
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// 变更门控等待上限
    /// </summary>
    private readonly TimeSpan _changeGateWaitTimeout;

    /// <summary>
    /// 当前异步流程是否持有变更锁
    /// </summary>
    private readonly AsyncLocal<bool> _gateHeld = new();

    /// <summary>
    /// 当前异步流程的变更锁所有权
    /// </summary>
    private readonly AsyncLocal<GateOwnership?> _gateOwner = new();

    /// <summary>
    /// 暂停屏障，非空时新操作排队等待
    /// </summary>
    private TaskCompletionSource? _pauseBarrier;

    /// <summary>
    /// 暂停屏障同步锁
    /// </summary>
    private readonly Lock _pauseSync = new();

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 当前 HTTP 请求访问器，可为空
    /// </summary>
    private readonly IHttpContextAccessor? _httpContextAccessor;

    /// <summary>
    /// 初始化变更门控
    /// </summary>
    /// <param name="logger">日志记录器</param>
    /// <param name="httpContextAccessor">当前 HTTP 请求访问器，默认空</param>
    /// <param name="changeGateWaitTimeout">变更门控等待上限，默认空表示 180 秒</param>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">等待上限不为正数时抛出</exception>
    public FurionPluginGateCoordinator(ILogger logger, IHttpContextAccessor? httpContextAccessor = null, TimeSpan? changeGateWaitTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (changeGateWaitTimeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(changeGateWaitTimeout), timeout, "The change gate wait timeout must be positive.");
        }

        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
        _changeGateWaitTimeout = changeGateWaitTimeout ?? s_changeGateWaitTimeout;
    }

    /// <summary>
    /// 当前异步流程是否持有变更锁
    /// </summary>
    public bool IsHeld => _gateHeld.Value;

    /// <summary>
    /// 暂停变更锁但保留暂停屏障
    /// </summary>
    /// <remarks>
    /// 暂停期间新管理操作等待。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>释放时重新取得变更锁并放开屏障</returns>
    /// <exception cref="InvalidOperationException">当前流程未持有变更锁或已暂停时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public ValueTask<IAsyncDisposable> PauseAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_gateHeld.Value)
        {
            throw new InvalidOperationException("The plugin registry change gate must be held before it can be paused.");
        }

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ownership = _gateOwner.Value ?? new GateOwnership();
        lock (_pauseSync)
        {
            if (_pauseBarrier is not null)
            {
                throw new InvalidOperationException("The plugin registry change gate is already paused by the current operation.");
            }

            _pauseBarrier = barrier;
        }

        ownership.OwnsGate = false;
        _gateOwner.Value = ownership;
        _gate.Release();
        return ValueTask.FromResult<IAsyncDisposable>(new PauseScope(this, barrier, ownership));
    }

    /// <summary>
    /// 重新取得变更锁并放开暂停屏障
    /// </summary>
    /// <param name="barrier">本次暂停的屏障</param>
    /// <param name="ownership">本次暂停对应的锁所有权记录</param>
    private async Task ResumeAsync(TaskCompletionSource barrier, GateOwnership ownership)
    {
        try
        {
            if (!await _gate.WaitAsync(_changeGateWaitTimeout, CancellationToken.None).ConfigureAwait(false))
            {
                throw FurionPluginOperationException.ChangeGateBusy(_changeGateWaitTimeout);
            }

            ownership.OwnsGate = true;
        }
        finally
        {
            lock (_pauseSync)
            {
                if (ReferenceEquals(_pauseBarrier, barrier))
                {
                    _pauseBarrier = null;
                }
            }

            barrier.TrySetResult();
        }
    }

    /// <summary>
    /// 暂停作用域，释放时恢复变更锁
    /// </summary>
    /// <param name="owner">门控</param>
    /// <param name="barrier">本次暂停的屏障</param>
    /// <param name="ownership">本次暂停对应的锁所有权记录</param>
    private sealed class PauseScope(
        FurionPluginGateCoordinator owner,
        TaskCompletionSource barrier,
        GateOwnership ownership) : IAsyncDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        private int _disposed;

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            await owner.ResumeAsync(barrier, ownership).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 一次变更锁获取的所有权记录
    /// </summary>
    private sealed class GateOwnership
    {
        /// <summary>
        /// 当前是否仍持有变更信号量许可，初始为真
        /// </summary>
        public bool OwnsGate { get; set; } = true;
    }

    /// <summary>
    /// 串行执行一个管理操作
    /// </summary>
    /// <remarks>
    /// 当前流程已持锁或从插件代码调用时直接拒绝。
    /// 其他并发流程排队等待。
    /// </remarks>
    /// <typeparam name="T">操作结果类型</typeparam>
    /// <param name="operation">管理操作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    /// <exception cref="ArgumentNullException">管理操作为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">已持有变更锁或从插件代码调用管理操作时抛出</exception>
    /// <exception cref="FurionPluginOperationException">等待门控超过上限时抛出，错误码为 <c>plugin.change_gate_busy</c></exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task<T> RunExclusiveAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (FurionPluginCallbackContext.IsActive || _gateHeld.Value)
        {
            if (_httpContextAccessor?.HttpContext is not null)
            {
                _logger.LogDebug("A nested plugin management call inside an HTTP request was rejected as a change gate reentrancy.");
            }

            throw FurionPluginOperationException.AdministrationReentrant();
        }

        using var gateWait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        gateWait.CancelAfter(_changeGateWaitTimeout);
        try
        {
            await _gate.WaitAsync(gateWait.Token).ConfigureAwait(false);
            while (true)
            {
                TaskCompletionSource? barrier;
                lock (_pauseSync)
                {
                    barrier = _pauseBarrier;
                }

                if (barrier is null)
                {
                    break;
                }

                _gate.Release();
                await barrier.Task.WaitAsync(gateWait.Token).ConfigureAwait(false);
                await _gate.WaitAsync(gateWait.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The plugin registry change gate stayed busy for {Timeout}; the management operation was rejected.", _changeGateWaitTimeout);
            throw FurionPluginOperationException.ChangeGateBusy(_changeGateWaitTimeout);
        }

        var previousHeld = _gateHeld.Value;
        var previousOwner = _gateOwner.Value;
        var ownership = new GateOwnership();
        _gateHeld.Value = true;
        _gateOwner.Value = ownership;
        try
        {
            return await operation().ConfigureAwait(false);
        }
        finally
        {
            _gateHeld.Value = previousHeld;
            _gateOwner.Value = previousOwner;
            if (ownership.OwnsGate)
            {
                _gate.Release();
            }
        }
    }
}
