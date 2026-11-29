// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// FurionMetrics 运行指标的测试
/// </summary>
/// <remarks>
/// 指标挂在同一个 Meter 上，测量前要等仪表绑定完成。
/// 绑定存在竞态，监听者按名字限时等待。
/// </remarks>
public sealed class FurionMetricsTests
{
    /// <summary>
    /// 预期全部指标名
    /// </summary>
    private static readonly string[] s_expectedInstruments =
    [
        "furion.plugin.activated",
        "furion.plugin.activation.duration",
        "furion.plugin.activation.failures",
        "furion.plugin.deactivated",
        "furion.plugin.installed",
        "furion.plugin.uninstalled",
        "furion.plugin.cache_anchor.succeeded",
        "furion.plugin.cache_anchor.failed",
        "furion.event.published",
        "furion.event.delivered",
        "furion.event.failed",
        "furion.event.canceled",
        "furion.watchdog.timeouts",
        "furion.watchdog.timeouts.evicted",
        "furion.external.process.started",
        "furion.external.process.crashed",
        "furion.plugin.call.total",
        "furion.plugin.call.failed",
        "furion.plugin.call.duration",
        "furion.plugin.unload_context_leaked",
        "furion.plugin.health",
        "furion.security.denied",
        "furion.plugin.health_check.evaluations",
        "furion.plugin.health_check.timeouts",
    ];

    /// <summary>
    /// 挂载只接收 Furion 仪表表的监听者，并等待目标仪表全部绑定
    /// </summary>
    /// <remarks>
    /// 进程级仪表绑定有竞态，用完成源等 InstrumentPublished 回调宣告绑定完成，再断言。
    /// </remarks>
    /// <param name="required">测量开始前必须完成绑定的仪表名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>指标监听者与已绑定仪表清单</returns>
    private static async Task<(MeterListener Listener, List<Instrument> Instruments)> AttachListenerAsync(string[] required, CancellationToken cancellationToken)
    {
        var instruments = new List<Instrument>();
        var bound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name != FurionMetrics.MeterName)
            {
                return;
            }

            lock (instruments)
            {
                instruments.Add(instrument);
                if (required.All(name => instruments.Exists(boundInstrument => boundInstrument.Name == name)))
                {
                    bound.TrySetResult();
                }

                meterListener.EnableMeasurementEvents(instrument);
            }
        };

        listener.Start();
        RuntimeHelpers.RunClassConstructor(typeof(FurionMetrics).TypeHandle);
        try
        {
            await bound.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
        catch (TimeoutException)
        {
            string[] missing;
            lock (instruments)
            {
                missing = [.. required.Where(name => !instruments.Exists(instrument => instrument.Name == name))];
            }

            throw new InvalidOperationException($"MeterListener did not bind instruments within the time limit: {string.Join(", ", missing)}");
        }

        lock (instruments)
        {
            return (listener, [.. instruments]);
        }
    }

    /// <summary>
    /// 创建端点调用客户端
    /// </summary>
    /// <param name="httpClient">测试 HTTP 客户端，由调用方释放</param>
    /// <returns>端点调用客户端</returns>
    private static FurionPluginEndpointClient CreateEndpointClient(HttpClient httpClient)
    {
        return new FurionPluginEndpointClient(static id => "furion/" + id,
            "caller",
            "http://localhost:5000/",
            httpClient,
            new FurionPluginCallKey(),
            new FurionPluginCallDepth(),
            tenant: null,
            TimeProvider.System);
    }

    /// <summary>
    /// 验证全部指标挂在 Furion 仪表表下且类型正确
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Instruments_PublishedUnderFurionMeter(CancellationToken cancellationToken)
    {
        var attached = await AttachListenerAsync(s_expectedInstruments, cancellationToken);
        using var listener = attached.Listener;
        var instruments = attached.Instruments;

        var names = instruments.Select(static instrument => instrument.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var expected in s_expectedInstruments)
        {
            await Assert.That(names).Contains(expected);
        }

        await Assert.That(instruments).All(instrument => instrument.Meter.Name == FurionMetrics.MeterName);
        await Assert.That(instruments).Contains(instrument => instrument.Name == "furion.plugin.activation.duration" && instrument is Histogram<double>);
        await Assert.That(instruments).Contains(instrument => instrument.Name == "furion.plugin.call.duration" && instrument is Histogram<double>);
    }

    /// <summary>
    /// 验证事件发布与成功投递发出运行指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EventPublish_RecordsPublishedAndDeliveredMetrics(CancellationToken cancellationToken)
    {
        var measurements = new ConcurrentBag<string>();
        using var listener = (await AttachListenerAsync(["furion.event.published", "furion.event.delivered"], cancellationToken)).Listener;
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName)
            {
                measurements.Add(instrument.Name);
            }
        });

        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        bus.Subscribe<string>(static async (payload, cancellationToken) => await Task.CompletedTask, "metrics-plugin");
        await bus.PublishAsync("metrics", cancellationToken);

        await Assert.That(measurements).Contains("furion.event.published");
        await Assert.That(measurements).Contains("furion.event.delivered");
    }

    /// <summary>
    /// 验证事件处理失败发出失败指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EventPublish_HandlerThrows_RecordsFailedMetric(CancellationToken cancellationToken)
    {
        var measurements = new ConcurrentBag<string>();
        using var listener = (await AttachListenerAsync(["furion.event.failed"], cancellationToken)).Listener;
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName)
            {
                measurements.Add(instrument.Name);
            }
        });

        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        bus.Subscribe<string>(static (payload, cancellationToken) => throw new InvalidOperationException("boom"), "metrics-plugin");
        await bus.PublishAsync("metrics", cancellationToken);

        await Assert.That(measurements).Contains("furion.event.failed");
    }

    /// <summary>
    /// 验证事件投递被取消时发出取消指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EventPublish_Canceled_RecordsCanceledMetric(CancellationToken cancellationToken)
    {
        var measurements = new ConcurrentBag<string>();
        using var listener = (await AttachListenerAsync(["furion.event.canceled"], cancellationToken)).Listener;
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName)
            {
                measurements.Add(instrument.Name);
            }
        });

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        bus.Subscribe<string>(async (payload, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        }, "cancel-plugin");

        var publishTask = bus.PublishAsync("cancel", cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        cancellation.Cancel();
        await Assert.That(async () => await publishTask).Throws<OperationCanceledException>();

        await Assert.That(measurements).Contains("furion.event.canceled");
    }

    /// <summary>
    /// 验证看门狗记录环形逐出时发出逐出指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WatchdogEviction_RecordsEvictedMetric(CancellationToken cancellationToken)
    {
        var evicted = 0;
        using var listener = (await AttachListenerAsync(["furion.watchdog.timeouts.evicted"], cancellationToken)).Listener;
        listener.SetMeasurementEventCallback<int>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && instrument.Name == "furion.watchdog.timeouts.evicted")
            {
                Interlocked.Add(ref evicted, value);
            }
        });

        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { PerPluginRecordLimit = 1, GlobalRecordLimit = 8 });
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        static FurionWatchdogTimeoutRecord Record(DateTimeOffset at) =>
            new("demo", "startup", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), FurionWatchdogDisposition.Abandoned, true, at);
        store.RecordTimeout(Record(t0));
        store.RecordTimeout(Record(t0.AddMinutes(1)));

        await Assert.That(evicted).IsEqualTo(1);
    }

    /// <summary>
    /// 验证插件间 HTTP 调用成功发出成功计数与耗时指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginCall_Success_RecordsTotalAndDurationMetrics(CancellationToken cancellationToken)
    {
        var token = Guid.NewGuid();
        using var measurementScope = new MeasurementScope(token);
        var longMeasurements = new ConcurrentBag<string>();
        var doubleMeasurements = new ConcurrentBag<string>();
        using var listener = (await AttachListenerAsync(["furion.plugin.call.total", "furion.plugin.call.duration"], cancellationToken)).Listener;
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && MeasurementScope.Token == token)
            {
                longMeasurements.Add(instrument.Name);
            }
        });
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && MeasurementScope.Token == token)
            {
                doubleMeasurements.Add(instrument.Name);
            }
        });

        var handler = new ConfigurableHandler(static (request, cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("true", Encoding.UTF8, "application/json"),
            }));
        using var httpClient = new HttpClient(handler);
        var client = CreateEndpointClient(httpClient);

        await client.GetAsync<bool>("demo", "ping", cancellationToken);

        await Assert.That(longMeasurements).Contains("furion.plugin.call.total");
        await Assert.That(longMeasurements).DoesNotContain("furion.plugin.call.failed");
        await Assert.That(doubleMeasurements).Contains("furion.plugin.call.duration");
    }

    /// <summary>
    /// 验证插件间 HTTP 调用传输异常发出失败计数与耗时指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginCall_TransportThrows_RecordsFailedMetric(CancellationToken cancellationToken)
    {
        var token = Guid.NewGuid();
        using var measurementScope = new MeasurementScope(token);
        var longMeasurements = new ConcurrentBag<string>();
        var doubleMeasurements = new ConcurrentBag<string>();
        using var listener = (await AttachListenerAsync(["furion.plugin.call.failed", "furion.plugin.call.duration"], cancellationToken)).Listener;
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && MeasurementScope.Token == token)
            {
                longMeasurements.Add(instrument.Name);
            }
        });
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, state) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && MeasurementScope.Token == token)
            {
                doubleMeasurements.Add(instrument.Name);
            }
        });

        var handler = new ConfigurableHandler(static (request, cancellationToken) => throw new HttpRequestException("connection refused"));
        using var httpClient = new HttpClient(handler);
        var client = CreateEndpointClient(httpClient);

        await Assert.That(() => client.GetAsync<bool>("demo", "ping", cancellationToken)).ThrowsExactly<HttpRequestException>();

        await Assert.That(longMeasurements).Contains("furion.plugin.call.failed");
        await Assert.That(longMeasurements).DoesNotContain("furion.plugin.call.total");
        await Assert.That(doubleMeasurements).Contains("furion.plugin.call.duration");
    }

    /// <summary>
    /// 隔离并行用例测量归属的作用域
    /// </summary>
    /// <remarks>
    /// 用 AsyncLocal 在当前异步流上挂一个测量标记。
    /// 并行用例各自开作用域，结束清空，指标计数不串用例。
    /// </remarks>
    private sealed class MeasurementScope : IDisposable
    {
        /// <summary>
        /// 当前异步流的测量标记
        /// </summary>
        private static readonly AsyncLocal<Guid?> s_current = new();

        /// <summary>
        /// 当前测量标记
        /// </summary>
        public static Guid? Token => s_current.Value;

        /// <summary>
        /// 初始化测量作用域
        /// </summary>
        /// <param name="token">测量标记</param>
        public MeasurementScope(Guid token) => s_current.Value = token;

        /// <inheritdoc />
        public void Dispose() => s_current.Value = null;
    }

    /// <summary>
    /// 按脚本返回响应的 HTTP 消息处理器假件
    /// </summary>
    /// <remarks>
    /// 继承 HttpMessageHandler，SendAsync 直接调用构造传入的响应委托。
    /// 伪造指标推送端点的响应，不发起真实网络请求。
    /// </remarks>
    /// <param name="respond">响应工厂</param>
    private sealed class ConfigurableHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request, cancellationToken);
    }
}
