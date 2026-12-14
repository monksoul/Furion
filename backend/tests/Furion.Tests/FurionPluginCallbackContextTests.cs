// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件回调上下文作用域测试
/// </summary>
public sealed class FurionPluginCallbackContextTests
{
    /// <summary>
    /// 验证回调结束后标记失效
    /// </summary>
    [Test]
    public async Task RunAsync_CompletedCallback_ReportsInactive()
    {
        await FurionPluginCallbackContext.RunAsync(async () =>
        {
            await Assert.That(FurionPluginCallbackContext.IsActive).IsTrue();
            await Task.Yield();
            await Assert.That(FurionPluginCallbackContext.IsActive).IsTrue();
        });

        await Assert.That(FurionPluginCallbackContext.IsActive).IsFalse();
    }

    /// <summary>
    /// 验证回调结束后运行的子任务标记为假
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunAsync_ChildTaskOutlivesCallback_ReportsInactive(CancellationToken cancellationToken)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? child = null;
        await FurionPluginCallbackContext.RunAsync(async () =>
        {
            child = Task.Run(async () =>
            {
                await release.Task;
                observed.TrySetResult(FurionPluginCallbackContext.IsActive);
            }, CancellationToken.None);
            await Task.Yield();
        });

        release.SetResult();
        var actual = await observed.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await child!.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(actual).IsFalse();
        await Assert.That(FurionPluginCallbackContext.IsActive).IsFalse();
    }

    /// <summary>
    /// 验证嵌套回调结束后外层仍处于活动状态
    /// </summary>
    [Test]
    public async Task RunAsync_NestedCallbacks_RestoreOuterState()
    {
        await FurionPluginCallbackContext.RunAsync(async () =>
        {
            await FurionPluginCallbackContext.RunAsync(() => Task.CompletedTask);
            await Assert.That(FurionPluginCallbackContext.IsActive).IsTrue();
        });

        await Assert.That(FurionPluginCallbackContext.IsActive).IsFalse();
    }
}
