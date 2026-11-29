// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 可反复触发的变更令牌源
/// </summary>
/// <remarks>
/// 消费者收到通知后重新读取配置或数据。
/// 触发后旧令牌源取消并释放，消费者仍可安全注册回调。
/// 释放可重复调用且只有首次生效，释放后返回永不触发的静止令牌。
/// </remarks>
internal sealed class FurionRefreshableChangeToken : IDisposable
{
    /// <summary>
    /// 释放后继续提供给消费者的静止令牌源
    /// </summary>
    /// <remarks>
    /// 这个令牌永不触发，也不释放。
    /// </remarks>
    private static readonly CancellationTokenSource s_releasedSource = new();

    /// <summary>
    /// 当前令牌源
    /// </summary>
    private CancellationTokenSource _source = new();

    /// <summary>
    /// 是否已释放
    /// </summary>
    private int _disposed;

    /// <summary>
    /// 变更与释放同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 读取当前变更令牌
    /// </summary>
    /// <returns>当前令牌，触发变更后已变更</returns>
    public IChangeToken GetChangeToken()
    {
        lock (_sync)
        {
            return new RefreshableChangeToken(_source.Token);
        }
    }

    /// <summary>
    /// 触发一次变更
    /// </summary>
    /// <remarks>
    /// 已释放时忽略调用。
    /// 回调抛出异常时旧令牌源仍会释放。
    /// </remarks>
    /// <exception cref="AggregateException">任一变更回调抛出异常时抛出</exception>
    public void Notify()
    {
        CancellationTokenSource? previous;
        lock (_sync)
        {
            if (_disposed != 0)
            {
                return;
            }

            previous = _source;
            _source = new CancellationTokenSource();
        }

        try
        {
            previous.Cancel();
        }
        finally
        {
            previous.Dispose();
        }
    }

    /// <summary>
    /// 释放令牌源
    /// </summary>
    /// <remarks>
    /// 释放不触发变更回调，也不使已发出的令牌失效。
    /// </remarks>
    public void Dispose()
    {
        CancellationTokenSource? previous;
        lock (_sync)
        {
            if (_disposed != 0)
            {
                return;
            }

            _disposed = 1;
            previous = _source;
            _source = s_releasedSource;
        }

        if (ReferenceEquals(previous, s_releasedSource))
        {
            return;
        }

        previous.Dispose();
    }

    /// <summary>
    /// 释放后仍可安全注册回调的变更令牌
    /// </summary>
    /// <remarks>
    /// 令牌源已释放时注册回调返回空注册，不抛出异常。
    /// </remarks>
    private sealed class RefreshableChangeToken : IChangeToken
    {
        /// <summary>
        /// 已发出的取消令牌
        /// </summary>
        private readonly CancellationToken _token;

        /// <summary>
        /// 初始化变更令牌
        /// </summary>
        /// <param name="token">已发出的取消令牌</param>
        public RefreshableChangeToken(CancellationToken token)
        {
            _token = token;
        }

        /// <summary>
        /// 令牌源是否已触发变更
        /// </summary>
        public bool HasChanged => _token.IsCancellationRequested;

        /// <summary>
        /// 是否支持变更回调
        /// </summary>
        public bool ActiveChangeCallbacks => true;

        /// <summary>
        /// 注册变更回调
        /// </summary>
        /// <param name="callback">回调委托</param>
        /// <param name="state">回调状态</param>
        /// <returns>变更回调注册，可释放</returns>
        public IDisposable RegisterChangeCallback(Action<object?> callback, object? state)
        {
            try
            {
                return _token.Register(callback, state);
            }
            catch (ObjectDisposedException)
            {
                return default(CancellationTokenRegistration);
            }
        }
    }
}
