// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 后台任务故障观测的测试
/// </summary>
/// <remarks>
/// 失败的后台任务必须留下一条错误日志，成功的任务不留下日志。
/// 观测本身不抛出，异常写日志失败也不向外传播。
/// 等待日志用信号完成，不按固定时长睡眠。
/// </remarks>
public sealed class FurionBackgroundTaskTests
{
    /// <summary>
    /// 验证失败的后台任务把异常写进日志
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Observe_FaultedTask_LogsOnceWithOperationAndPlugin(CancellationToken cancellationToken)
    {
        var logger = new RecordingLogger();
        var task = Task.FromException(new InvalidOperationException("boom"));

        FurionBackgroundTask.Observe(task, logger, "process-exit-watch", "demo");

        await logger.FirstError.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(logger.ErrorCount).IsEqualTo(1);
        await Assert.That(logger.LastMessage).Contains("process-exit-watch");
        await Assert.That(logger.LastMessage).Contains("demo");
        await Assert.That(logger.LastException).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>
    /// 验证成功的后台任务不写日志
    /// </summary>
    /// <remarks>
    /// 失败续体只挂在失败的任务上，成功任务不会调度续体，因此这一断言不依赖等待。
    /// </remarks>
    [Test]
    public async Task Observe_CompletedTask_LogsNothing()
    {
        var logger = new RecordingLogger();

        FurionBackgroundTask.Observe(Task.CompletedTask, logger, "process-exit-watch", null);
        FurionBackgroundTask.Observe(Task.FromResult(0), logger, "process-exit-watch", "demo");

        await Assert.That(logger.ErrorCount).IsEqualTo(0);
        await Assert.That(logger.FirstError.Task).IsNotCompleted();
    }

    /// <summary>
    /// 验证日志记录器自身失败不会向外抛出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Observe_LoggerThrows_Swallows(CancellationToken cancellationToken)
    {
        var logger = new RecordingLogger { ThrowOnError = true };

        FurionBackgroundTask.Observe(Task.FromException(new InvalidOperationException("boom")), logger, "process-exit-watch", null);

        await logger.FirstError.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(logger.ErrorCount).IsEqualTo(1);
    }

    /// <summary>
    /// 记录调用次数与最后一条错误的日志记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 首条错误的信号
        /// </summary>
        public TaskCompletionSource<bool> FirstError { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 错误级日志条数
        /// </summary>
        public int ErrorCount { get; private set; }

        /// <summary>
        /// 最后一条日志文本
        /// </summary>
        public string LastMessage { get; private set; } = string.Empty;

        /// <summary>
        /// 最后一条日志的异常
        /// </summary>
        public Exception? LastException { get; private set; }

        /// <summary>
        /// 写错误日志时是否抛出
        /// </summary>
        public bool ThrowOnError { get; init; }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel is not LogLevel.Error)
            {
                return;
            }

            ErrorCount++;
            LastMessage = formatter(state, exception);
            LastException = exception;
            FirstError.TrySetResult(true);
            if (ThrowOnError)
            {
                throw new InvalidOperationException("logger failure");
            }
        }
    }
}
