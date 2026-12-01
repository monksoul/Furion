// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;

namespace Furion.Tests;

/// <summary>
/// 缓冲日志采集的停机测试
/// </summary>
/// <remarks>
/// 停机前的日志留在缓冲。
/// 停机后写入的日志不再进入缓冲。
/// </remarks>
public sealed class FurionLogCaptureTests
{
    /// <summary>
    /// 验证停机保留末条日志且之后的日志不进缓冲
    /// </summary>
    [Test]
    public async Task Stop_KeepsLastLogBeforeStopAndDropsAfterStop()
    {
        var buffer = new FurionLogBuffer();
        using var factory = LoggerFactory.Create(static builder => builder.SetMinimumLevel(LogLevel.Information));
        var lifetime = new StoppingLifetime();
        var provider = FurionObservabilityModule.AttachBufferLogger(factory, lifetime, buffer);
        var logger = factory.CreateLogger("capture-test");

        logger.LogInformation("log-before-stop");

        lifetime.Stop();

        var before = buffer.Query(null, "capture-test", null, 1, 10);
        var record = (await Assert.That(before.Items).HasSingleItem())!;
        await Assert.That(record.Message).IsEqualTo("log-before-stop");

        logger.LogInformation("log-after-stop");
        await Assert.That(buffer.Query(null, "capture-test", "log-after-stop", 1, 10).Items).IsEmpty();

        provider.Dispose();
    }

    /// <summary>
    /// 可主动停止的宿主生命周期替身
    /// </summary>
    private sealed class StoppingLifetime : IHostApplicationLifetime
    {
        /// <summary>
        /// 停止阶段取消源
        /// </summary>
        private readonly CancellationTokenSource _stopping = new();

        /// <summary>
        /// 已停止阶段取消源
        /// </summary>
        private readonly CancellationTokenSource _stopped = new();

        /// <inheritdoc />
        public CancellationToken ApplicationStarted => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => _stopping.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => _stopped.Token;

        /// <inheritdoc />
        public void StopApplication()
        {
            if (!_stopping.IsCancellationRequested)
            {
                _stopping.Cancel();
            }

            if (!_stopped.IsCancellationRequested)
            {
                _stopped.Cancel();
            }
        }

        /// <summary>
        /// 触发停止阶段
        /// </summary>
        public void Stop() => StopApplication();
    }
}
