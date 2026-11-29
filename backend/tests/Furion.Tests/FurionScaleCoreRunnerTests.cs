// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 规模链路执行缓存测试
/// </summary>
/// <remarks>
/// 容量矩阵与权威规模用例共用执行主体时，同一进程内每个键只真正执行一次。
/// </remarks>
public sealed class FurionScaleCoreRunnerTests
{
    /// <summary>
    /// 验证同一键只执行一次并复用耗时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunOnce_SameKey_ExecutesBodyOnce(CancellationToken cancellationToken)
    {
        var executions = 0;
        var key = "runner-same-" + Guid.NewGuid().ToString("N");

        var first = await FurionScaleCoreRunner.RunOnceAsync(key, _ =>
        {
            Interlocked.Increment(ref executions);
            return Task.CompletedTask;
        }, cancellationToken);
        var second = await FurionScaleCoreRunner.RunOnceAsync(key, _ =>
        {
            Interlocked.Increment(ref executions);
            return Task.CompletedTask;
        }, cancellationToken);

        await Assert.That(executions).IsEqualTo(1);
        await Assert.That(second).IsEqualTo(first);
        await Assert.That(FurionScaleCoreRunner.ExecutionCount(key)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证不同键各自执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunOnce_DifferentKeys_ExecuteEachBody(CancellationToken cancellationToken)
    {
        var executions = 0;
        var prefix = "runner-diff-" + Guid.NewGuid().ToString("N");

        await FurionScaleCoreRunner.RunOnceAsync(prefix + "-a", _ =>
        {
            Interlocked.Increment(ref executions);
            return Task.CompletedTask;
        }, cancellationToken);
        await FurionScaleCoreRunner.RunOnceAsync(prefix + "-b", _ =>
        {
            Interlocked.Increment(ref executions);
            return Task.CompletedTask;
        }, cancellationToken);

        await Assert.That(executions).IsEqualTo(2);
    }

    /// <summary>
    /// 验证执行失败后允许同一键重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunOnce_Failure_AllowsRetry(CancellationToken cancellationToken)
    {
        var key = "runner-retry-" + Guid.NewGuid().ToString("N");

        await Assert.That(() => FurionScaleCoreRunner.RunOnceAsync(key,
            _ => throw new InvalidOperationException("first run fails"),
            cancellationToken)).ThrowsExactly<InvalidOperationException>();

        var elapsed = await FurionScaleCoreRunner.RunOnceAsync(key, _ => Task.CompletedTask, cancellationToken);

        await Assert.That(elapsed).IsGreaterThanOrEqualTo(TimeSpan.Zero);
        await Assert.That(FurionScaleCoreRunner.ExecutionCount(key)).IsEqualTo(2);
    }
}
