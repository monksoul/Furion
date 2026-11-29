// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 插件在途请求计数测试
/// </summary>
/// <remarks>
/// 在途请求指插件正在处理还没结束的请求。
/// 停用插件前按插件取消这些请求。
/// </remarks>
public sealed class FurionPluginRequestTrackerTests
{
    /// <summary>
    /// 验证登记、注销与取消的参数校验
    /// </summary>
    [Test]
    public async Task InvalidArguments_Throw()
    {
        var tracker = new FurionPluginRequestTracker();

        var exception = (await Assert.That(() => tracker.Register(" ", new DefaultHttpContext())).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => tracker.Register("demo", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("context");
        var exception3 = (await Assert.That(() => tracker.Release("demo", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("handle");
        var exception4 = (await Assert.That(() => tracker.CancelAll(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证登记与注销按插件分组计数
    /// </summary>
    [Test]
    public async Task Register_And_Release_TrackCountPerPlugin()
    {
        var tracker = new FurionPluginRequestTracker();

        var handle = tracker.Register("demo", new DefaultHttpContext());

        await Assert.That(tracker.Count("demo")).IsEqualTo(1);
        await Assert.That(tracker.Count("other")).IsEqualTo(0);

        tracker.Release("demo", handle);

        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证未登记插件注销句柄仍被释放
    /// </summary>
    [Test]
    public async Task Release_UnknownPlugin_StillDisposesHandle()
    {
        var tracker = new FurionPluginRequestTracker();
        var handle = tracker.Register("demo", new DefaultHttpContext());
        tracker.CancelAll("demo");

        tracker.Release("other", handle);

        await Assert.That(() => handle.Cancellation.Cancel()).ThrowsExactly<ObjectDisposedException>();
    }

    /// <summary>
    /// 验证取消只影响归属插件的执行中请求
    /// </summary>
    [Test]
    public async Task CancelAll_CancelsOwnedRequestsOnly()
    {
        var tracker = new FurionPluginRequestTracker();
        var first = tracker.Register("demo", new DefaultHttpContext());
        var second = tracker.Register("demo", new DefaultHttpContext());
        var other = tracker.Register("other", new DefaultHttpContext());

        var canceled = tracker.CancelAll("demo");

        await Assert.That(canceled).IsEqualTo(2);
        await Assert.That(first.Cancellation.Token).IsCancellationRequested();
        await Assert.That(second.Cancellation.Token).IsCancellationRequested();
        await Assert.That(other.Cancellation.Token).IsNotCancellationRequested();
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
        await Assert.That(tracker.Count("other")).IsEqualTo(1);
    }

    /// <summary>
    /// 验证批量取消后到达的登记被立即取消，重新激活后恢复
    /// </summary>
    /// <remarks>
    /// 插件停用后路由表重建期间，命中旧端点的请求会晚于批量取消到达。
    /// 这类请求立即取消，插件代码不再执行。
    /// </remarks>
    [Test]
    public async Task Register_AfterCancelAll_IsCanceledUntilResume()
    {
        var tracker = new FurionPluginRequestTracker();
        var inFlight = tracker.Register("demo", new DefaultHttpContext());

        var canceled = tracker.CancelAll("demo");

        await Assert.That(canceled).IsEqualTo(1);
        var late = tracker.Register("demo", new DefaultHttpContext());
        await Assert.That(late.Cancellation.Token).IsCancellationRequested();
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
        tracker.Release("demo", late);

        tracker.Resume("demo");
        var resumed = tracker.Register("demo", new DefaultHttpContext());
        await Assert.That(resumed.Cancellation.Token).IsNotCancellationRequested();
        await Assert.That(tracker.Count("demo")).IsEqualTo(1);

        tracker.Release("demo", resumed);
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
        await Assert.That(() => resumed.Cancellation.Cancel()).ThrowsExactly<ObjectDisposedException>();
    }

    /// <summary>
    /// 验证豁免标记保护的请求不被批量取消
    /// </summary>
    /// <remarks>
    /// 管理面插件升级自身时，升级请求正在停用当前插件，批量取消不得取消发起方自身，否则响应永远写不出。
    /// </remarks>
    [Test]
    public async Task CancelAll_ExemptedRequest_IsNotCanceled()
    {
        var tracker = new FurionPluginRequestTracker();
        var exempted = tracker.Register("demo", new DefaultHttpContext());
        var other = tracker.Register("demo", new DefaultHttpContext());

        using (tracker.ExemptCurrent(exempted.Id, "demo"))
        {
            var canceled = tracker.CancelAll("demo");
            await Assert.That(canceled).IsEqualTo(1);
        }

        await Assert.That(exempted.Cancellation.Token).IsNotCancellationRequested();
        await Assert.That(other.Cancellation.Token).IsCancellationRequested();
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证豁免的发起方请求退出在途排空计数，释放时不再重复递减
    /// </summary>
    /// <remarks>
    /// 发起方在操作返回前不会结束，排空等待不得等它。
    /// 登记仍然保留，注销时也不会把计数减成负数。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExemptCurrent_RemovesInitiatorFromDrainCount(CancellationToken cancellationToken)
    {
        var tracker = new FurionPluginRequestTracker();
        var exempted = tracker.Register("demo", new DefaultHttpContext());
        var other = tracker.Register("demo", new DefaultHttpContext());
        await Assert.That(tracker.ActiveCount("demo")).IsEqualTo(2);

        using (tracker.ExemptCurrent(exempted.Id, "demo"))
        {
            await Assert.That(tracker.ActiveCount("demo")).IsEqualTo(1);
            await Assert.That(tracker.Count("demo")).IsEqualTo(2);
        }

        await Assert.That(tracker.ActiveCount("demo")).IsEqualTo(1);

        tracker.Release("demo", exempted);
        await Assert.That(tracker.ActiveCount("demo")).IsEqualTo(1);

        var draining = tracker.WaitForDrainAsync("demo");
        await Assert.That(draining.IsCompleted).IsFalse();
        tracker.Release("demo", other);
        await Assert.That(tracker.ActiveCount("demo")).IsEqualTo(0);
        await draining.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);
    }

    /// <summary>
    /// 验证未登记插件取消返回零
    /// </summary>
    [Test]
    public async Task CancelAll_UnknownPlugin_ReturnsZero()
    {
        var tracker = new FurionPluginRequestTracker();

        await Assert.That(tracker.CancelAll("ghost")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证卸载后忘记退役标记，重新登记不再被取消
    /// </summary>
    [Test]
    public async Task Forget_ClearsRetiredMarker()
    {
        var tracker = new FurionPluginRequestTracker();
        tracker.CancelAll("demo");

        tracker.Forget("demo");
        var handle = tracker.Register("demo", new DefaultHttpContext());

        await Assert.That(handle.Cancellation.Token).IsNotCancellationRequested();
        tracker.Release("demo", handle);
    }

    /// <summary>
    /// 验证已释放句柄在取消时静默跳过
    /// </summary>
    [Test]
    public async Task CancelAll_DisposedHandle_SkipsSilently()
    {
        var tracker = new FurionPluginRequestTracker();
        var handle = tracker.Register("demo", new DefaultHttpContext());
        handle.Cancellation.Dispose();

        var canceled = tracker.CancelAll("demo");

        await Assert.That(canceled).IsEqualTo(0);
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证打开的 SSE 流不持有在途请求排空信号
    /// </summary>
    /// <remarks>
    /// SSE 流是长连接，插件停用只断开它，不等它结束。
    /// 排空信号在只剩长连接时保持已完成。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Register_EventStreamRequest_DoesNotHoldInFlightDrain(CancellationToken cancellationToken)
    {
        var tracker = new FurionPluginRequestTracker();
        var handle = tracker.Register("demo", CreateEventStreamContext());

        await Assert.That(tracker.ActiveCount("demo")).IsEqualTo(0);
        await tracker.WaitForDrainAsync("demo").WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);

        tracker.Release("demo", handle);
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证升级开始只断开长连接，普通在途请求继续得到宽限
    /// </summary>
    /// <remarks>
    /// 长连接在升级开始时被取消，客户端自行重连。
    /// 普通在途请求不受这一步影响，仍按原有宽限等待退出。
    /// </remarks>
    [Test]
    public async Task CancelLongLived_CancelsEventStreamOnly()
    {
        var tracker = new FurionPluginRequestTracker();
        var stream = tracker.Register("demo", CreateEventStreamContext());
        var plain = tracker.Register("demo", new DefaultHttpContext());

        var canceled = tracker.CancelLongLived("demo");

        await Assert.That(canceled).IsEqualTo(1);
        await Assert.That(stream.Cancellation.Token).IsCancellationRequested();
        await Assert.That(plain.Cancellation.Token).IsNotCancellationRequested();
        await Assert.That(tracker.ActiveCount("demo")).IsEqualTo(1);

        tracker.Release("demo", stream);
        tracker.Release("demo", plain);
        await Assert.That(tracker.Count("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 创建声明 SSE 产出的请求上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateEventStreamContext()
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(string), ["text/event-stream"])),
            "event-stream"));
        return context;
    }
}
