// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 响应活动记录流的取消语义测试
/// </summary>
/// <remarks>
/// 令牌已取消导致的写入与刷新取消按连接中止处理，不记录时刻也不向外抛。
/// 令牌未取消时取消异常与非取消异常都照常抛出。
/// </remarks>
public sealed class FurionResponseActivityStreamTests
{
    /// <summary>
    /// 验证正常写入记录最近写出时刻
    /// </summary>
    [Test]
    public async Task WriteAsync_SuccessfulWrite_TouchesTimestamp()
    {
        var timeProvider = new FakeTimeProvider();
        var stream = new FurionResponseActivityStream(new MemoryStream(), timeProvider);
        var initial = stream.LastActivityTimestamp;
        timeProvider.Advance(TimeSpan.FromSeconds(1));

        await stream.WriteAsync(new byte[] { 1 }, CancellationToken.None);

        await Assert.That(stream.LastActivityTimestamp).IsNotEqualTo(initial);
        await Assert.That(stream.LastActivityTimestamp).IsEqualTo(timeProvider.GetTimestamp());
    }

    /// <summary>
    /// 验证正常刷新记录最近写出时刻
    /// </summary>
    [Test]
    public async Task FlushAsync_SuccessfulFlush_TouchesTimestamp()
    {
        var timeProvider = new FakeTimeProvider();
        var stream = new FurionResponseActivityStream(new MemoryStream(), timeProvider);
        var initial = stream.LastActivityTimestamp;
        timeProvider.Advance(TimeSpan.FromSeconds(1));

        await stream.FlushAsync(CancellationToken.None);

        await Assert.That(stream.LastActivityTimestamp).IsNotEqualTo(initial);
        await Assert.That(stream.LastActivityTimestamp).IsEqualTo(timeProvider.GetTimestamp());
    }

    /// <summary>
    /// 验证已取消令牌的异步写入取消按连接中止处理
    /// </summary>
    [Test]
    public async Task WriteAsync_CanceledToken_DoesNotThrowAndKeepsTimestamp()
    {
        var timeProvider = new FakeTimeProvider();
        var stream = new FurionResponseActivityStream(new CancelingStream(throwSynchronously: false), timeProvider);
        var initial = stream.LastActivityTimestamp;
        timeProvider.Advance(TimeSpan.FromMinutes(1));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await stream.WriteAsync(new byte[] { 1 }, source.Token);

        await Assert.That(stream.LastActivityTimestamp).IsEqualTo(initial);
    }

    /// <summary>
    /// 验证已取消令牌的同步写入取消按连接中止处理
    /// </summary>
    [Test]
    public async Task WriteAsync_SynchronousCancellation_CanceledToken_DoesNotThrowAndKeepsTimestamp()
    {
        var timeProvider = new FakeTimeProvider();
        var stream = new FurionResponseActivityStream(new CancelingStream(throwSynchronously: true), timeProvider);
        var initial = stream.LastActivityTimestamp;
        timeProvider.Advance(TimeSpan.FromMinutes(1));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await stream.WriteAsync(new byte[] { 1 }, source.Token);

        await Assert.That(stream.LastActivityTimestamp).IsEqualTo(initial);
    }

    /// <summary>
    /// 验证令牌未取消时写入取消照常抛出
    /// </summary>
    [Test]
    public async Task WriteAsync_UncanceledToken_PropagatesCancellation()
    {
        var stream = new FurionResponseActivityStream(new CancelingStream(throwSynchronously: false), new FakeTimeProvider());

        var exception = (await Assert.That(async () => await stream.WriteAsync(new byte[] { 1 }, CancellationToken.None)).Throws<OperationCanceledException>())!;

        await Assert.That(exception).IsNotNull();
    }

    /// <summary>
    /// 验证已取消令牌的异步刷新取消按连接中止处理
    /// </summary>
    [Test]
    public async Task FlushAsync_CanceledToken_DoesNotThrowAndKeepsTimestamp()
    {
        var timeProvider = new FakeTimeProvider();
        var stream = new FurionResponseActivityStream(new CancelingStream(throwSynchronously: false), timeProvider);
        var initial = stream.LastActivityTimestamp;
        timeProvider.Advance(TimeSpan.FromMinutes(1));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await stream.FlushAsync(source.Token);

        await Assert.That(stream.LastActivityTimestamp).IsEqualTo(initial);
    }

    /// <summary>
    /// 验证已取消令牌的同步刷新取消按连接中止处理
    /// </summary>
    [Test]
    public async Task FlushAsync_SynchronousCancellation_CanceledToken_DoesNotThrowAndKeepsTimestamp()
    {
        var timeProvider = new FakeTimeProvider();
        var stream = new FurionResponseActivityStream(new CancelingStream(throwSynchronously: true), timeProvider);
        var initial = stream.LastActivityTimestamp;
        timeProvider.Advance(TimeSpan.FromMinutes(1));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await stream.FlushAsync(source.Token);

        await Assert.That(stream.LastActivityTimestamp).IsEqualTo(initial);
    }

    /// <summary>
    /// 验证令牌未取消时刷新取消照常抛出
    /// </summary>
    [Test]
    public async Task FlushAsync_UncanceledToken_PropagatesCancellation()
    {
        var stream = new FurionResponseActivityStream(new CancelingStream(throwSynchronously: false), new FakeTimeProvider());

        var exception = (await Assert.That(async () => await stream.FlushAsync(CancellationToken.None)).Throws<OperationCanceledException>())!;

        await Assert.That(exception).IsNotNull();
    }

    /// <summary>
    /// 验证写入的非取消异常照常抛出
    /// </summary>
    [Test]
    public async Task WriteAsync_Fault_PropagatesException()
    {
        var stream = new FurionResponseActivityStream(new FaultingStream(), new FakeTimeProvider());

        var exception = (await Assert.That(async () => await stream.WriteAsync(new byte[] { 1 }, CancellationToken.None)).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).IsEqualTo(FaultingStream.FaultMessage);
    }

    /// <summary>
    /// 验证刷新的非取消异常照常抛出
    /// </summary>
    [Test]
    public async Task FlushAsync_Fault_PropagatesException()
    {
        var stream = new FurionResponseActivityStream(new FaultingStream(), new FakeTimeProvider());

        var exception = (await Assert.That(async () => await stream.FlushAsync(CancellationToken.None)).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).IsEqualTo(FaultingStream.FaultMessage);
    }

    /// <summary>
    /// 写入与刷新都抛取消异常的流
    /// </summary>
    /// <remarks>
    /// 同步模式在调用点直接抛出，异步模式返回带异常的任务。
    /// </remarks>
    /// <param name="throwSynchronously">是否在调用点同步抛出</param>
    private sealed class CancelingStream(bool throwSynchronously) : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => false;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => true;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc />
        public override Task FlushAsync(CancellationToken cancellationToken) => throwSynchronously
            ? throw new OperationCanceledException(cancellationToken)
            : Task.FromException(new OperationCanceledException(cancellationToken));

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => throwSynchronously
            ? throw new OperationCanceledException(cancellationToken)
            : ValueTask.FromException(new OperationCanceledException(cancellationToken));
    }

    /// <summary>
    /// 写入与刷新都抛非取消异常的流
    /// </summary>
    private sealed class FaultingStream : Stream
    {
        /// <summary>
        /// 固定异常消息
        /// </summary>
        public const string FaultMessage = "The inner stream failed.";

        /// <inheritdoc />
        public override bool CanRead => false;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => true;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc />
        public override Task FlushAsync(CancellationToken cancellationToken) => Task.FromException(new InvalidOperationException(FaultMessage));

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException(new InvalidOperationException(FaultMessage));
    }
}
