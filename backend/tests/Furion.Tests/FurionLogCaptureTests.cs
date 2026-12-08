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
    /// 验证结构化字段与作用域属性被保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Capture_PreservesStructuredFields(CancellationToken cancellationToken)
    {
        var buffer = new FurionLogBuffer();
        using var provider = new FurionBufferLoggerProvider(buffer);
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Information).AddProvider(provider));
        var logger = factory.CreateLogger("structured-capture");

        using (logger.BeginScope(new Dictionary<string, object?> { ["RequestId"] = "req-42" }))
        {
            logger.LogInformation("user {Username} from {Country}", "alice", "CN");
        }

        var record = await WaitForRecordAsync(buffer, cancellationToken);
        await Assert.That(record.Properties).IsNotNull();
        await Assert.That(record.Properties!).ContainsKey("RequestId");
        await Assert.That(record.Properties!["RequestId"]).IsEqualTo("req-42");
        await Assert.That(record.Properties!["Username"]).IsEqualTo("alice");
        await Assert.That(record.Properties!["Country"]).IsEqualTo("CN");
        await Assert.That(record.Properties!).DoesNotContainKey("{OriginalFormat}");
    }

    /// <summary>
    /// 验证敏感键的值在属性与消息里都被掩码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Capture_SecretShapedValue_IsMasked(CancellationToken cancellationToken)
    {
        var buffer = new FurionLogBuffer();
        using var provider = new FurionBufferLoggerProvider(buffer);
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Information).AddProvider(provider));
        var logger = factory.CreateLogger("secret-capture");

        logger.LogInformation("login {Username} with {Password}", "alice", "super-secret-value");

        var record = await WaitForRecordAsync(buffer, cancellationToken);
        await Assert.That(record.Properties).IsNotNull();
        await Assert.That(record.Properties!["Password"]).IsEqualTo("***");
        await Assert.That(record.Properties!["Username"]).IsEqualTo("alice");
        await Assert.That(record.Message).DoesNotContain("super-secret-value");
        await Assert.That(record.Message).Contains("***");
    }

    /// <summary>
    /// 等待后台搬移任务把一条日志写入缓冲
    /// </summary>
    /// <param name="buffer">日志缓冲</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入的日志记录</returns>
    private static async Task<FurionLogRecord> WaitForRecordAsync(FurionLogBuffer buffer, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var record = buffer.Query(null, null, null, 1, 10).Items.FirstOrDefault();
            if (record is not null)
            {
                return record;
            }

            await Task.Delay(20, cancellationToken);
        }

        throw new TimeoutException("The buffer logger did not write the record within 5 seconds.");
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
