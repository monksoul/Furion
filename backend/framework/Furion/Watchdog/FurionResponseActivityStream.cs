// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 记录最近一次写出时刻的响应体流
/// </summary>
/// <remarks>
/// 不拥有内层流，释放包装器不释放响应体。
/// 令牌已取消导致的写或刷新取消按连接中止处理，不向外抛。
/// </remarks>
internal sealed class FurionResponseActivityStream : Stream
{
    /// <summary>
    /// 内层响应体流
    /// </summary>
    private readonly Stream _inner;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化活动记录流
    /// </summary>
    /// <param name="inner">内层响应体流</param>
    /// <param name="timeProvider">时钟</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionResponseActivityStream(Stream inner, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _inner = inner;
        _timeProvider = timeProvider;
        LastWriteTimestamp = timeProvider.GetTimestamp();
    }

    /// <summary>
    /// 最近一次写出或刷新的时间戳
    /// </summary>
    public long LastWriteTimestamp { get; private set; }

    /// <inheritdoc />
    public override bool CanRead => _inner.CanRead;

    /// <inheritdoc />
    public override bool CanSeek => _inner.CanSeek;

    /// <inheritdoc />
    public override bool CanWrite => _inner.CanWrite;

    /// <inheritdoc />
    public override long Length => _inner.Length;

    /// <inheritdoc />
    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    /// <inheritdoc />
    public override void Flush()
    {
        _inner.Flush();
        Touch();
    }

    /// <inheritdoc />
    /// <remarks>
    /// 令牌已取消时按连接中止处理，不记录刷新时刻。
    /// </remarks>
    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _inner.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        Touch();
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

    /// <inheritdoc />
    public override int Read(Span<byte> buffer) => _inner.Read(buffer);

    /// <inheritdoc />
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        _inner.ReadAsync(buffer, cancellationToken);

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

    /// <inheritdoc />
    public override void SetLength(long value) => _inner.SetLength(value);

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        _inner.Write(buffer, offset, count);
        Touch();
    }

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _inner.Write(buffer);
        Touch();
    }

    /// <inheritdoc />
    /// <remarks>
    /// 令牌已取消时按连接中止处理，其他取消异常照常抛出。
    /// </remarks>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ValueTask write;
        try
        {
            write = _inner.WriteAsync(buffer, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.CompletedTask;
        }

        if (write.IsCompletedSuccessfully)
        {
            Touch();
            return write;
        }

        return AwaitWriteAsync(write, cancellationToken);
    }

    /// <inheritdoc />
    public override void WriteByte(byte value)
    {
        _inner.WriteByte(value);
        Touch();
    }

    /// <summary>
    /// 释放包装器
    /// </summary>
    /// <param name="disposing">是否释放托管资源</param>
    protected override void Dispose(bool disposing)
    {
    }

    /// <summary>
    /// 等待写入完成后记录时刻
    /// </summary>
    /// <remarks>
    /// 令牌已取消时按连接中止处理，不记录时刻。
    /// </remarks>
    /// <param name="write">内层写入任务</param>
    /// <param name="cancellationToken">写入令牌</param>
    private async ValueTask AwaitWriteAsync(ValueTask write, CancellationToken cancellationToken)
    {
        try
        {
            await write.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        Touch();
    }

    /// <summary>
    /// 记录当前时刻
    /// </summary>
    private void Touch() => LastWriteTimestamp = _timeProvider.GetTimestamp();
}
