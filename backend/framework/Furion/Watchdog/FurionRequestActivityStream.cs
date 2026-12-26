// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 记录最近一次读取时刻的请求体流
/// </summary>
/// <remarks>
/// 读取时刻随每次读取更新。
/// </remarks>
internal sealed class FurionRequestActivityStream : FurionActivityStream
{
    /// <summary>
    /// 初始化活动记录流
    /// </summary>
    /// <param name="inner">内层请求体流</param>
    /// <param name="timeProvider">时钟</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionRequestActivityStream(Stream inner, TimeProvider timeProvider) : base(inner, timeProvider)
    {
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = base.Read(buffer, offset, count);
        Touch();
        return read;
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        var read = base.Read(buffer);
        Touch();
        return read;
    }

    /// <inheritdoc />
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count,
        CancellationToken cancellationToken)
    {
        var read = await base.ReadAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false);
        Touch();
        return read;
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        var read = await base.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        Touch();
        return read;
    }

    /// <inheritdoc />
    public override int ReadByte()
    {
        var value = base.ReadByte();
        Touch();
        return value;
    }
}
