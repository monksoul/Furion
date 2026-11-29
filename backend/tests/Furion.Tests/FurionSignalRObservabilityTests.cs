// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Furion.Tests;

/// <summary>
/// SignalR 可观测信息与长连接行为的测试
/// </summary>
/// <remarks>
/// hub 的授权判断由看门狗盯着，看门狗负责发现卡住的调用。
/// 超时按插件归因，会输出超时事件与指标。
/// 一次调用被拒绝只让这一次失败，连接还在。
/// hub 的长连接不会被请求级调用限时中止。
/// </remarks>
public sealed class FurionSignalRObservabilityTests
{
    /// <summary>
    /// SignalR 探针插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// hub 授权判定超时输出按插件归因的超时事件与指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubAuthorizationCheck_Timeout_IsAttributedToPluginByWatchdogEventAndMetric(CancellationToken cancellationToken)
    {
        var timeouts = new List<int>();
        var phases = new List<string>();
        using var listener = TestHelpers.AttachCounterListener("furion.watchdog.timeouts", timeouts, phases, "phase");

        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, invocationTimeout: TimeSpan.FromSeconds(1), cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var timeoutEvent = new TaskCompletionSource<FurionWatchdogTimeoutRecord>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var subscription = app.Services.GetRequiredService<IFurionEventBus>().Subscribe<FurionWatchdogTimeoutEvent>((@event, _) =>
            {
                timeoutEvent.TrySetResult(@event.Record);
                return Task.CompletedTask;
            });

            await using var connection = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/permission", "hang-granted");
            await SignalRHubClient.StartAsync(connection, cancellationToken);

            var exception = (await Assert.That(() => connection.InvokeAsync("Secured", cancellationToken)).ThrowsExactly<HubException>())!;
            await Assert.That(exception.Message).Contains("Secured");
            await Assert.That(exception.Message).Contains("signalr-plugin.signalr.invoke");

            var record = await timeoutEvent.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            await Assert.That(record.PluginId).IsEqualTo(PluginId);
            await Assert.That(record.Phase).IsEqualTo("invocation");
            await Assert.That(timeouts).Contains(static value => value > 0);
            await Assert.That(phases).Contains("invocation");
            TestContext.Current!.Output.WriteLine($"[signalr.observability] watchdogPlugin={record.PluginId} phase={record.Phase} counterSamples={timeouts.Count}");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// hub 长连接不会被请求级插件调用限时中止
    /// </summary>
    /// <remarks>
    /// 请求级限时只约束短请求，hub 端点不在其内。
    /// 连接存活超过限时后仍可调用与收推送。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubConnection_SurvivesBeyondPluginInvocationTimeout(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, invocationTimeout: TimeSpan.FromSeconds(1), cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(connection, cancellationToken);
            var pushes = SignalRHubClient.Collect(connection);

            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            connection.Closed += _ =>
            {
                closed.TrySetResult();
                return Task.CompletedTask;
            };
            var settled = await Task.WhenAny(closed.Task, Task.Delay(TimeSpan.FromSeconds(3), cancellationToken));
            await Assert.That(settled).IsNotSameReferenceAs(closed.Task).Because("the hub connection must stay open past the request-level invocation timeout.");

            await Assert.That(await connection.InvokeAsync<string>("Ping", cancellationToken)).StartsWith("pong:signalr-plugin:");
            await connection.InvokeAsync("PushAll", "after-timeout", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(pushes, cancellationToken: cancellationToken)).IsEqualTo("after-timeout");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// hub 方法体超时只让本次调用失败，同一连接随后仍可用
    /// </summary>
    /// <remarks>
    /// 挂起方法在宿主配置的插件调用限时内失败，超时事件与指标按插件归因到 hub 阶段，连接不被中止。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubMethodTimeout_FailsOnlyTheCallAndConnectionStaysUsable(CancellationToken cancellationToken)
    {
        var counterSamples = new List<int>();
        var counterPhases = new List<string>();
        using var listener = TestHelpers.AttachCounterListener("furion.watchdog.timeouts", counterSamples, counterPhases, "phase");

        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, invocationTimeout: TimeSpan.FromSeconds(1), cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var timeoutEvent = new TaskCompletionSource<FurionWatchdogTimeoutRecord>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var subscription = app.Services.GetRequiredService<IFurionEventBus>().Subscribe<FurionWatchdogTimeoutEvent>((@event, _) =>
            {
                timeoutEvent.TrySetResult(@event.Record);
                return Task.CompletedTask;
            });

            await using var connection = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(connection, cancellationToken);
            var pushes = SignalRHubClient.Collect(connection);

            var watch = Stopwatch.StartNew();
            var invocation = connection.InvokeAsync("Hang", cancellationToken);
            var exception = (await Assert.That(() => invocation.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken)).ThrowsExactly<HubException>())!;
            watch.Stop();
            await Assert.That(exception.Message).Contains("Hang");
            await Assert.That(exception.Message).Contains(PluginId);
            TestContext.Current!.Output.WriteLine($"[signalr.isolation] hangCallFailedAfterMs={watch.Elapsed.TotalMilliseconds:F1} message={exception.Message}");

            await Assert.That(connection.State).IsEqualTo(HubConnectionState.Connected);
            await Assert.That(await connection.InvokeAsync<string>("Ping", cancellationToken)).StartsWith("pong:signalr-plugin:");
            await connection.InvokeAsync("PushAll", "after-hang-timeout", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(pushes, cancellationToken: cancellationToken)).IsEqualTo("after-hang-timeout");

            var record = await timeoutEvent.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            await Assert.That(record.PluginId).IsEqualTo(PluginId);
            await Assert.That(record.Phase).IsEqualTo(FurionDefaults.WatchdogHubPhase);
            await Assert.That(record.Timeout).IsEqualTo(TimeSpan.FromSeconds(1));
            await Assert.That(counterSamples).Contains(static value => value > 0);
            await Assert.That(counterPhases).Contains(FurionDefaults.WatchdogHubPhase);
            TestContext.Current!.Output.WriteLine($"[signalr.isolation] watchdogPlugin={record.PluginId} phase={record.Phase} timeout={record.Timeout} counterSamples={counterSamples.Count}");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 服务端流的枚举阶段不在单次调用限时内
    /// </summary>
    /// <remarks>
    /// 单次调用限时只覆盖 hub 方法返回流对象之前的执行，枚举由 SignalR 调度器驱动，元素间隔超过限时也照常送达。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ServerStreamingEnumeration_IsNotBoundedByTheInvocationTimeout(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, invocationTimeout: TimeSpan.FromSeconds(1), cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(connection, cancellationToken);

            var items = await ReadStreamAsync(connection, "SlowStream", cancellationToken).WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            TestContext.Current!.Output.WriteLine("[signalr.isolation] slowStreamItems=" + string.Join(",", items));
            await Assert.That(items).IsEquivalentTo(new[] { "slow-0", "slow-1" }, CollectionOrdering.Matching);
            await Assert.That(connection.State).IsEqualTo(HubConnectionState.Connected);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 挂起调用超时后卸载插件仍零残留
    /// </summary>
    /// <remarks>
    /// 连接关闭后挂起调用完成，卸载后装载上下文回收且不登记待重启。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubMethodTimeout_ThenUninstall_LeavesZeroResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, invocationTimeout: TimeSpan.FromSeconds(1), cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var runtimeHost = (FurionPluginRuntimeHost)app.Services.GetRequiredService<IFurionPluginHost>();
            var loadContext = PluginResidueAssertions.CaptureLoadContext(runtimeHost, PluginId);

            var connection = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(connection, cancellationToken);
            var invocation = connection.InvokeAsync("Hang", cancellationToken);
            await Assert.That(() => invocation.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken)).ThrowsExactly<HubException>();
            await connection.DisposeAsync();

            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await registry.DrainReclamationsAsync(PluginId, cancellationToken);
            await PluginResidueAssertions.AssertCollectedAsync(loadContext, "An abandoned hub invocation must not keep the plugin load context alive; the hang ends with the connection.", cancellationToken);

            var pendingRestart = app.Services.GetRequiredService<FurionPendingLedger>().GetRestarts().Any(static restart => restart.PluginId == PluginId);
            await Assert.That(pendingRestart).IsFalse().Because("A hub invocation timeout must not leave a pending-restart residue.");
            TestContext.Current!.Output.WriteLine("[signalr.isolation] uninstallAfterHangTimeout loadContextCollected=True pendingRestart=False");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 按顺序读完一条服务端流
    /// </summary>
    /// <param name="connection">已建连接</param>
    /// <param name="method">流方法名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按到达顺序排列的元素</returns>
    private static async Task<List<string>> ReadStreamAsync(HubConnection connection, string method, CancellationToken cancellationToken)
    {
        var items = new List<string>();
        await foreach (var item in connection.StreamAsync<string>(method, cancellationToken))
        {
            items.Add(item);
        }

        return items;
    }
}
