// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 插件可释放资源批量释放测试
/// </summary>
/// <remarks>
/// 可释放资源指实现 <see cref="IDisposable" /> 或 <see cref="IAsyncDisposable" /> 的对象。
/// 先释放最后登记的资源，同时实现两种释放接口时优先异步释放。
/// 单个资源失败或挂死不阻断其余资源释放。
/// </remarks>
public sealed class FurionPluginResourceLedgerTests
{
    /// <summary>
    /// 验证登记为空的对象返回假，日志记录器为空时抛异常
    /// </summary>
    [Test]
    public async Task Register_NullResource_ReturnsFalseAndNullLoggerThrows()
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);

        await Assert.That(resources.Register(null)).IsFalse();
        var exception = (await Assert.That(() => new FurionPluginResourceLedger(null!, TimeSpan.FromSeconds(5), "demo", TimeProvider.System)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证取消登记后不再代释放
    /// </summary>
    /// <remarks>
    /// 取消登记按引用匹配，取走对象后由调用方自己释放。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unregister_RemovesWithoutDisposing(CancellationToken cancellationToken)
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        var order = new List<string>();
        var probe = new SyncProbe("taken", order);
        await Assert.That(resources.Register(probe)).IsTrue();

        await Assert.That(resources.Unregister(probe)).IsTrue();
        await Assert.That(resources.Unregister(probe)).IsFalse();
        await Assert.That(resources.Unregister(null)).IsFalse();

        await resources.DisposeAllAsync(cancellationToken);
        await Assert.That(order).IsEmpty();
    }

    /// <summary>
    /// 验证非正数释放限时被拒绝
    /// </summary>
    [Test]
    public async Task Constructor_NonPositiveTimeout_ThrowsArgumentOutOfRangeException()
    {
        var exception = (await Assert.That(() => new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.Zero, "demo", TimeProvider.System)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("disposeTimeout");
        var exception2 = (await Assert.That(() => new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromMilliseconds(-1), "demo", TimeProvider.System)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("disposeTimeout");
    }

    /// <summary>
    /// 验证空白插件标识被拒绝
    /// </summary>
    [Test]
    public async Task Constructor_BlankPluginId_ThrowsArgumentException()
    {
        var exception = (await Assert.That(() => new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(1), " ", TimeProvider.System)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证逆序释放与异步优先
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeAllAsync_ReverseOrderAndAsyncFirst(CancellationToken cancellationToken)
    {
        var order = new List<string>();
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        resources.Register(new SyncProbe("first", order));
        resources.Register(new AsyncProbe("second", order));
        resources.Register((IAsyncDisposable)new BothProbe("third", order));

        await resources.DisposeAllAsync(cancellationToken);

        await Assert.That(order).IsEquivalentTo(["third", "second", "first"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证单个失败不阻断其余资源释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeAllAsync_IsolatesFailures(CancellationToken cancellationToken)
    {
        var order = new List<string>();
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        resources.Register(new SyncProbe("after", order));
        resources.Register(new ThrowingSync());

        await resources.DisposeAllAsync(cancellationToken);

        await Assert.That(order).IsEquivalentTo(["after"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证资源释放响应取消记为取消结局且不抛出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeAllAsync_CancelingResource_DoesNotThrow(CancellationToken cancellationToken)
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        resources.Register(new CancelingAsync());

        await resources.DisposeAllAsync(cancellationToken);
    }

    /// <summary>
    /// 验证单个资源释放挂死被限时放弃，不阻断其余资源释放与卸载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeAllAsync_HangingResource_IsBoundedAndReleasesOthers(CancellationToken cancellationToken)
    {
        var hanging = new HangingAsyncResource();
        try
        {
            var order = new List<string>();
            var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromMilliseconds(50), "demo", TimeProvider.System);
            resources.Register(hanging);
            resources.Register(new SyncProbe("after", order));

            var dispose = resources.DisposeAllAsync(cancellationToken);

            var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
            while (order.Count == 0 && DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(20, cancellationToken);
            }

            await Assert.That(order).IsEquivalentTo(["after"], CollectionOrdering.Matching);
            await dispose.AsTask().WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
        finally
        {
            hanging.Release();
        }
    }

    /// <summary>
    /// 验证释放只执行一次，重复释放保持幂等
    /// </summary>
    /// <remarks>
    /// 释放后登记处不再接收新资源，再次释放不重复处理已释放资源。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeAllAsync_IsIdempotentAndRejectsNewRegistrations(CancellationToken cancellationToken)
    {
        var order = new List<string>();
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        resources.Register(new SyncProbe("first", order));
        await resources.DisposeAllAsync(cancellationToken);

        var exception = await Assert.That(() => resources.Register(new SyncProbe("second", order))).ThrowsExactly<ObjectDisposedException>();
        await resources.DisposeAllAsync(cancellationToken);

        await Assert.That(order).IsEquivalentTo(["first"], CollectionOrdering.Matching);
        await Assert.That(exception).IsNotNull();
    }

    /// <summary>
    /// 释放时往顺序清单记一笔的同步探针资源
    /// </summary>
    /// <remarks>
    /// 用断言记录顺序验证批量释放的先后次序。
    /// </remarks>
    /// <param name="name">记录名</param>
    /// <param name="order">释放顺序记录</param>
    private sealed class SyncProbe(string name, List<string> order) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => order.Add(name);
    }

    /// <summary>
    /// 释放时往顺序清单记一笔的异步探针资源
    /// </summary>
    /// <remarks>
    /// 用断言记录顺序验证异步释放排在同步前面。
    /// </remarks>
    /// <param name="name">记录名</param>
    /// <param name="order">释放顺序记录</param>
    private sealed class AsyncProbe(string name, List<string> order) : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            order.Add(name);
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 同时实现同步与异步释放的探针资源
    /// </summary>
    /// <remarks>
    /// 异步释放记原名，同步释放记原名加 -sync。
    /// 验证双接口资源走异步路径。
    /// </remarks>
    /// <param name="name">记录名</param>
    /// <param name="order">释放顺序记录</param>
    private sealed class BothProbe(string name, List<string> order) : IDisposable, IAsyncDisposable
    {
        /// <inheritdoc />
        public void Dispose() => order.Add(name + "-sync");

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            order.Add(name);
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 释放时抛异常的故障注入资源
    /// </summary>
    /// <remarks>
    /// 故障注入指测试里让部件抛异常来验证框架容错。
    /// 验证单个资源释放失败不阻断其余资源释放。
    /// </remarks>
    private sealed class ThrowingSync : IDisposable
    {
        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">释放时抛出</exception>
        public void Dispose() => throw new InvalidOperationException("boom");
    }

    /// <summary>
    /// 释放时抛出取消异常的资源
    /// </summary>
    /// <remarks>
    /// 验证取消只记录，释放不抛出。
    /// </remarks>
    private sealed class CancelingAsync : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync() => ValueTask.FromException(new OperationCanceledException());
    }

    /// <summary>
    /// 释放后挂死直到手动放行的异步资源
    /// </summary>
    /// <remarks>
    /// 异步释放等到 <see cref="Release" /> 放行才返回。
    /// 验证挂死资源被限时放弃且不阻断其余释放。
    /// </remarks>
    private sealed class HangingAsyncResource : IAsyncDisposable
    {
        /// <summary>
        /// 挂死的释放等待的放行信号
        /// </summary>
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        public ValueTask DisposeAsync() => new(_done.Task);

        /// <summary>
        /// 放行挂死的释放
        /// </summary>
        public void Release() => _done.TrySetResult();
    }

    /// <summary>
    /// 验证同一对象重复登记只释放一次
    /// </summary>
    [Test]
    public async Task Register_Duplicate_DisposesOnce()
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        var resource = new CountingDisposable();
        await Assert.That(resources.Register(resource)).IsTrue();
        await Assert.That(resources.Register(resource)).IsTrue();

        await resources.DisposeAllAsync();

        await Assert.That(resource.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证释放后登记被拒绝且不释放新资源
    /// </summary>
    [Test]
    public async Task Register_AfterDispose_ThrowsWithoutBlocking()
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        await resources.DisposeAllAsync();
        var resource = new CountingDisposable();

        await Assert.That(() => resources.Register(resource)).ThrowsExactly<ObjectDisposedException>();
        await Assert.That(resource.DisposeCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证多个挂死资源共享同一份释放预算
    /// </summary>
    /// <remarks>
    /// 释放总耗时受单份预算约束，不随挂死资源数线性增长。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeAllAsync_HangingResources_ShareSingleBudget(CancellationToken cancellationToken)
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromMilliseconds(200), "demo", TimeProvider.System);
        var hanging = new List<HangingAsyncResource>();
        for (var index = 0; index < 3; index++)
        {
            var resource = new HangingAsyncResource();
            hanging.Add(resource);
            resources.Register(resource);
        }

        var stopwatch = Stopwatch.StartNew();
        await resources.DisposeAllAsync(cancellationToken);
        stopwatch.Stop();

        await Assert.That(stopwatch.ElapsedMilliseconds).IsLessThan(450L);
        foreach (var resource in hanging)
        {
            resource.Release();
        }
    }

    /// <summary>
    /// 验证释放预算耗尽后跳过剩余资源并告警列出其类型
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeAll_BudgetExhausted_LogsSkippedResourceTypes(CancellationToken cancellationToken)
    {
        var clock = new BudgetAdvancingTimeProvider();
        var logger = new RecordingLogger();
        var order = new List<string>();
        var resources = new FurionPluginResourceLedger(logger, TimeSpan.FromMilliseconds(200), "demo", clock);
        resources.Register(new SyncProbe("skipped-sync", order));
        resources.Register(new AsyncProbe("skipped-async", order));
        resources.Register(new BudgetBurningResource(clock));

        await resources.DisposeAllAsync(cancellationToken);

        await Assert.That(order).IsEmpty()
            .Because("resources left after the shared dispose budget is exhausted must be skipped instead of being given a one-tick window.");
        await Assert.That(logger.Messages.Count(static message => message.Contains("budget", StringComparison.OrdinalIgnoreCase))).IsEqualTo(1)
            .Because("the exhausted budget must be reported exactly once.");
        var warning = logger.Messages.Single(static message => message.Contains("budget", StringComparison.OrdinalIgnoreCase));
        await Assert.That(warning).Contains("SyncProbe");
        await Assert.That(warning).Contains("AsyncProbe");
    }

    /// <summary>
    /// 验证选项监听随资源台账释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OnChange_OptionsMonitor_DisposedWithLedger(CancellationToken cancellationToken)
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        var monitor = new ManualOptionsMonitor<SampleOptions>();
        var changes = 0;
        var handle = monitor.OnChange(resources, (_, _) => changes++);

        monitor.Raise(new SampleOptions());
        await Assert.That(changes).IsEqualTo(1);

        await resources.DisposeAllAsync(cancellationToken);
        monitor.Raise(new SampleOptions());
        handle.Dispose();

        await Assert.That(changes).IsEqualTo(1);
        await Assert.That(monitor.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证配置重载监听随资源台账释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OnChange_Configuration_DisposedWithLedger(CancellationToken cancellationToken)
    {
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "demo", TimeProvider.System);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["value"] = "one" })
            .Build();
        var changes = new List<string?>();
        var handle = configuration.OnChange(resources, current => changes.Add(current["value"]));

        var provider = ((IConfigurationRoot)configuration).Providers.Single();
        provider.Set("value", "two");
        ((IConfigurationRoot)configuration).Reload();
        await Assert.That(changes).Contains("two");

        await resources.DisposeAllAsync(cancellationToken);
        provider.Set("value", "three");
        ((IConfigurationRoot)configuration).Reload();
        handle.Dispose();

        await Assert.That(changes).DoesNotContain("three");
    }

    /// <summary>
    /// 受测选项
    /// </summary>
    private sealed class SampleOptions;

    /// <summary>
    /// 可手动触发变更的选项监视器
    /// </summary>
    /// <typeparam name="T">选项类型</typeparam>
    private sealed class ManualOptionsMonitor<T> : IOptionsMonitor<T>
    {
        /// <summary>
        /// 当前选项值
        /// </summary>
        public T CurrentValue { get; private set; } = default!;

        /// <summary>
        /// 已释放的订阅数
        /// </summary>
        public int DisposeCount { get; private set; }

        /// <summary>
        /// 当前变更回调
        /// </summary>
        private Action<T, string?>? _listener;

        /// <inheritdoc />
        public T Get(string? name) => CurrentValue;

        /// <inheritdoc />
        public IDisposable OnChange(Action<T, string?> listener)
        {
            _listener = listener;
            return new Subscription(this);
        }

        /// <summary>
        /// 触发选项变更
        /// </summary>
        /// <param name="value">新的选项值</param>
        public void Raise(T value)
        {
            CurrentValue = value;
            _listener?.Invoke(value, null);
        }

        /// <summary>
        /// 移除选项监听
        /// </summary>
        /// <param name="owner">选项监视器</param>
        private sealed class Subscription(ManualOptionsMonitor<T> owner) : IDisposable
        {
            /// <summary>
            /// 是否已释放
            /// </summary>
            private int _disposed;

            /// <inheritdoc />
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return;
                }

                owner._listener = null;
                owner.DisposeCount++;
            }
        }
    }

    /// <summary>
    /// 记录释放次数的可释放对象
    /// </summary>
    private sealed class CountingDisposable : IDisposable
    {
        /// <summary>
        /// 已释放次数
        /// </summary>
        public int DisposeCount { get; private set; }

        /// <inheritdoc />
        public void Dispose() => DisposeCount++;
    }

    /// <summary>
    /// 释放时将共享释放预算推进到耗尽的资源
    /// </summary>
    /// <remarks>
    /// 资源按登记逆序释放，本资源最后登记，最先释放。
    /// </remarks>
    /// <param name="clock">可推进的测试时钟</param>
    private sealed class BudgetBurningResource(BudgetAdvancingTimeProvider clock) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => clock.Advance(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// 可手动推进时间戳的测试时钟
    /// </summary>
    /// <remarks>
    /// 时间戳为启动时刻加上手动推进量。
    /// </remarks>
    private sealed class BudgetAdvancingTimeProvider : TimeProvider
    {
        /// <summary>
        /// 时钟启动时刻
        /// </summary>
        private readonly long _start = Stopwatch.GetTimestamp();

        /// <summary>
        /// 手动推进的时间戳刻度
        /// </summary>
        private long _advancedTicks;

        /// <inheritdoc />
        public override long GetTimestamp() => _start + Interlocked.Read(ref _advancedTicks);

        /// <inheritdoc />
        public override long TimestampFrequency => Stopwatch.Frequency;

        /// <summary>
        /// 推进时间戳
        /// </summary>
        /// <param name="delta">推进量</param>
        public void Advance(TimeSpan delta) => Interlocked.Add(ref _advancedTicks, (long)(delta.TotalSeconds * Stopwatch.Frequency));
    }

    /// <summary>
    /// 把日志消息收进列表的测试日志记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 已记录的日志消息
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
