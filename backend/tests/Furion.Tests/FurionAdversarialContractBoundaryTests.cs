// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 能力面与句柄边界对抗测试
/// </summary>
/// <remarks>
/// 覆盖并发重入、重复释放、跨插件误用与已取消令牌。
/// 公开契约一律给出确定语义与冻结错误码，绝不静默，绝不裸抛。
/// </remarks>
public sealed class FurionAdversarialContractBoundaryTests
{
    /// <summary>
    /// 验证并发登记同一随机串只有一次被接受
    /// </summary>
    [Test]
    public async Task NonceStore_ConcurrentDuplicateNonce_ExactlyOneAccepted()
    {
        var store = new FurionRequestNonceStore();
        var accepted = 0;
        var workers = Enumerable.Range(0, 64).Select(_ => Task.Run(() =>
        {
            if (!store.TryConsume("shared-nonce", 300))
            {
                Interlocked.Increment(ref accepted);
            }
        })).ToArray();

        await Task.WhenAll(workers);

        await Assert.That(accepted).IsEqualTo(1);
    }

    /// <summary>
    /// 验证并发登记互异随机串全部被接受
    /// </summary>
    [Test]
    public async Task NonceStore_ConcurrentDistinctNonces_AllAccepted()
    {
        var store = new FurionRequestNonceStore();
        var accepted = 0;
        var workers = Enumerable.Range(0, 256).Select(index => Task.Run(() =>
        {
            if (!store.TryConsume("nonce-" + index, 300))
            {
                Interlocked.Increment(ref accepted);
            }
        })).ToArray();

        await Task.WhenAll(workers);

        await Assert.That(accepted).IsEqualTo(256);
    }

    /// <summary>
    /// 验证并发登记与注销后零残留
    /// </summary>
    [Test]
    public async Task RequestTracker_ConcurrentRegisterRelease_NoResidue()
    {
        var tracker = new FurionPluginRequestTracker();
        var context = new DefaultHttpContext();
        var workers = Enumerable.Range(0, 128).Select(_ => Task.Run(() =>
        {
            var handle = tracker.Register("demo", context);
            tracker.Release("demo", handle);
        })).ToArray();

        await Task.WhenAll(workers);

        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
        await Assert.That(tracker.CancelAll("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证重复释放幂等且绝不抛异常
    /// </summary>
    [Test]
    public async Task RequestTracker_DoubleRelease_IsIdempotent()
    {
        var tracker = new FurionPluginRequestTracker();
        var handle = tracker.Register("demo", new DefaultHttpContext());

        tracker.Release("demo", handle);
        tracker.Release("demo", handle);

        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证跨插件释放不污染他人分组且原分组仍可取消
    /// </summary>
    [Test]
    public async Task RequestTracker_CrossPluginRelease_IsolatedBuckets()
    {
        var tracker = new FurionPluginRequestTracker();
        var handle = tracker.Register("owner", new DefaultHttpContext());

        tracker.Release("intruder", handle);

        await Assert.That(tracker.Count("owner")).IsEqualTo(1);
        await Assert.That(tracker.CancelAll("owner")).IsEqualTo(0);
        await Assert.That(tracker.Count("owner")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证取消未登记插件返回零
    /// </summary>
    [Test]
    public async Task RequestTracker_CancelAllUnknownPlugin_ReturnsZero()
    {
        var tracker = new FurionPluginRequestTracker();
        tracker.Register("demo", new DefaultHttpContext());

        await Assert.That(tracker.CancelAll("other")).IsEqualTo(0);
        await Assert.That(tracker.Count("demo")).IsEqualTo(1);
        await Assert.That(tracker.CancelAll("demo")).IsEqualTo(1);
    }

    /// <summary>
    /// 验证宿主取消令牌已取消时如实上抛取消而非判定超时
    /// </summary>
    [Test]
    public async Task Watchdog_CanceledHostToken_PropagatesCancellation()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        var exception = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(
            cancellationToken => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken),
            TimeSpan.FromSeconds(30),
            "demo",
            FurionDefaults.WatchdogInvocationPhase,
            NullLogger.Instance,
            TimeProvider.System,
            canceled.Token)).Throws<OperationCanceledException>())!;

        await Assert.That(exception).IsNotTypeOf<FurionPluginOperationException>();
    }

    /// <summary>
    /// 验证回调忽略已取消令牌并即时完成时正常返回
    /// </summary>
    [Test]
    public async Task Watchdog_CallbackCompletesDespiteCanceledToken_Returns()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var calls = 0;

        await FurionPluginWatchdog.RunLifecycleAsync(
            _ => { calls++; return Task.CompletedTask; },
            TimeSpan.FromSeconds(30),
            "demo",
            FurionDefaults.WatchdogInvocationPhase,
            NullLogger.Instance,
            TimeProvider.System,
            canceled.Token);

        await Assert.That(calls).IsEqualTo(1);
    }
}
