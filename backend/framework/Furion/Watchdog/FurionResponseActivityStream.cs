// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 记录最近一次写出时刻的响应体流
/// </summary>
/// <remarks>
/// 令牌已取消导致的写或刷新取消按连接中止处理，不向外抛。
/// </remarks>
internal sealed class FurionResponseActivityStream : FurionActivityStream
{
    /// <summary>
    /// 初始化活动记录流
    /// </summary>
    /// <param name="inner">内层响应体流</param>
    /// <param name="timeProvider">时钟</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionResponseActivityStream(Stream inner, TimeProvider timeProvider) : base(inner, timeProvider)
    {
    }

    /// <inheritdoc />
    public override void Flush()
    {
        base.Flush();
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
            await base.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        Touch();
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        base.Write(buffer, offset, count);
        Touch();
    }

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        base.Write(buffer);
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
            write = base.WriteAsync(buffer, cancellationToken);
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
        base.WriteByte(value);
        Touch();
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
}
