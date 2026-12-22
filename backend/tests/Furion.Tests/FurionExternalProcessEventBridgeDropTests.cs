// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using DiagnosticProcess = System.Diagnostics.Process;
using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Runtime.ExternalProcess;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 进程型插件事件桥队列满时的丢弃测试
/// </summary>
/// <remarks>
/// 队列满时入队返回假，宿主记警告并累加失败计数。
/// 容量内的入队全部成功。
/// </remarks>
public sealed class FurionExternalProcessEventBridgeDropTests
{
    /// <summary>
    /// 事件桥队列容量
    /// </summary>
    private const int EventQueueCapacity = 256;

    /// <summary>
    /// 事件投递失败计数指标名
    /// </summary>
    private const string EventFailedMetricName = "furion.event.failed";

    /// <summary>
    /// 队列满丢弃的原因标签值
    /// </summary>
    private const string QueueFullReason = "external_process_queue_full";

    /// <summary>
    /// 验证容量内入队成功且满后入队返回假
    /// </summary>
    [Test]
    public async Task TryEnqueueEvent_QueueFull_ReturnsFalse()
    {
        using var process = DiagnosticProcess.GetCurrentProcess();
        using var entry = CreateEntry("queue-full", process, 1);

        for (var index = 0; index < EventQueueCapacity; index++)
        {
            await Assert.That(entry.TryEnqueueEvent("Probe", new DropProbeEvent(), null)).IsTrue();
        }

        await Assert.That(entry.TryEnqueueEvent("Probe", new DropProbeEvent(), null)).IsFalse();
    }

    /// <summary>
    /// 验证队列满丢弃时记警告并累加失败计数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AttachEventBridge_QueueFull_LogsWarningAndCountsDrop(CancellationToken cancellationToken)
    {
        using var stalled = StalledListener.Start();
        var factory = new RecordingLoggerFactory();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        using var host = new FurionExternalProcessHost(
            new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()),
            new FurionOptions(),
            factory,
            factory.CreateLogger<FurionExternalProcessHost>(),
            new FurionProcessRuntimeObservation(new FurionProcessIoProbe()),
            bus);
        using var process = DiagnosticProcess.GetCurrentProcess();
        using var entry = CreateEntry("bridge-drop", process, stalled.Port);
        var reasons = new ConcurrentQueue<string>();
        using var listener = ListenEventFailed(reasons);
        using var subscription = host.AttachEventBridge(entry, new FurionPluginProcess { Events = ["*"] });

        for (var index = 0; index < 600; index++)
        {
            await bus.PublishAsync(new DropProbeEvent(), cancellationToken);
        }

        await Assert.That(factory.Messages.Any(message => message.Contains("is full", StringComparison.Ordinal))).IsTrue();
        await Assert.That(reasons.Contains(QueueFullReason)).IsTrue();
    }

    /// <summary>
    /// 构造进程条目
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="process">测试进程</param>
    /// <param name="port">回环端口</param>
    /// <returns>进程条目</returns>
    private static FurionExternalProcessEntry CreateEntry(string pluginId, DiagnosticProcess process, int port) =>
        new(pluginId, process, port, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");

    /// <summary>
    /// 监听事件投递失败计数
    /// </summary>
    /// <param name="reasons">收集原因标签值</param>
    /// <returns>指标监听者，用完释放</returns>
    private static MeterListener ListenEventFailed(ConcurrentQueue<string> reasons)
    {
        var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && instrument.Name == EventFailedMetricName)
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "reason")
                {
                    reasons.Enqueue(tag.Value?.ToString() ?? string.Empty);
                }
            }
        });
        listener.Start();
        RuntimeHelpers.RunClassConstructor(typeof(FurionMetrics).TypeHandle);
        return listener;
    }

    /// <summary>
    /// 事件桥丢弃测试用事件
    /// </summary>
    private sealed record DropProbeEvent;

    /// <summary>
    /// 只接受连接不回响应的回环监听器
    /// </summary>
    /// <remarks>
    /// 回环连接被接受后不再回写，事件桥推送停在等待响应处。
    /// </remarks>
    private sealed class StalledListener : IDisposable
    {
        /// <summary>
        /// TCP 监听器
        /// </summary>
        private readonly TcpListener _listener;

        /// <summary>
        /// 停止信号
        /// </summary>
        private readonly CancellationTokenSource _cancellation = new();

        /// <summary>
        /// 已接受连接
        /// </summary>
        private readonly List<TcpClient> _clients = [];

        /// <summary>
        /// 连接清单同步锁
        /// </summary>
        private readonly Lock _gate = new();

        /// <summary>
        /// 初始化并启动监听
        /// </summary>
        /// <param name="listener">TCP 监听器</param>
        private StalledListener(TcpListener listener)
        {
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _ = AcceptLoopAsync();
        }

        /// <summary>
        /// 回环端口
        /// </summary>
        public int Port { get; }

        /// <summary>
        /// 启动一个只接受连接的监听器
        /// </summary>
        /// <returns>已启动的监听器</returns>
        public static StalledListener Start()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return new StalledListener(listener);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _cancellation.Cancel();
            _listener.Stop();
            lock (_gate)
            {
                foreach (var client in _clients)
                {
                    client.Dispose();
                }

                _clients.Clear();
            }

            _cancellation.Dispose();
        }

        /// <summary>
        /// 接受连接并挂起
        /// </summary>
        private async Task AcceptLoopAsync()
        {
            try
            {
                while (!_cancellation.IsCancellationRequested)
                {
                    var client = await _listener.AcceptTcpClientAsync(_cancellation.Token);
                    lock (_gate)
                    {
                        _clients.Add(client);
                    }
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }
    }

    /// <summary>
    /// 记录日志正文的日志工厂
    /// </summary>
    private sealed class RecordingLoggerFactory : ILoggerFactory
    {
        /// <summary>
        /// 已记录日志正文
        /// </summary>
        private readonly List<string> _messages = [];

        /// <summary>
        /// 输出同步锁
        /// </summary>
        private readonly Lock _gate = new();

        /// <summary>
        /// 已记录日志正文
        /// </summary>
        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_gate)
                {
                    return [.. _messages];
                }
            }
        }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this);

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <summary>
        /// 记录一条日志正文
        /// </summary>
        /// <param name="message">日志正文</param>
        public void Record(string message)
        {
            lock (_gate)
            {
                _messages.Add(message);
            }
        }

        /// <summary>
        /// 把正文写回日志工厂的日志记录器
        /// </summary>
        /// <param name="owner">日志工厂</param>
        private sealed class RecordingLogger(RecordingLoggerFactory owner) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Record(formatter(state, exception));
        }
    }
}
