// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using EventListenerBase = System.Diagnostics.Tracing.EventListener;
using EventSourceBase = System.Diagnostics.Tracing.EventSource;
using Furion.Plugins.Registry;
using Furion.Plugins.Scope;

namespace Furion.Tests.PinnedPlugin;

/// <summary>
/// 钉住源验收入口插件
/// </summary>
/// <remarks>
/// 启动时起一个周期定时器并订阅进程级静态事件，停止时释放定时器并写下停止标记。
/// 插件自身不泄漏任何资源，用来验证宿主清除外部钉住后可以当场回收装载上下文。
/// </remarks>
public sealed class PinnedPlugin : IFurionPlugin
{
    /// <summary>
    /// 停止标记文件路径的环境变量名
    /// </summary>
    public const string StopMarkerVariable = "FURION_PINNED_STOP_MARKER";

    /// <summary>
    /// 定时器
    /// </summary>
    private PeriodicTimer? _timer;

    /// <summary>
    /// 定时器取消源
    /// </summary>
    private CancellationTokenSource? _shutdown;

    /// <summary>
    /// 进程级静态事件处理器
    /// </summary>
    private static EventHandler? s_processExitHandler;

    /// <summary>
    /// 停止次数
    /// </summary>
    public static int StopCount { get; private set; }

    /// <summary>
    /// 泄漏线程的放行闸门
    /// </summary>
    /// <remarks>
    /// 线程停在该信号上构成真实的托管线程根，用例先断言上下文不回收，再放行断言最终回收。
    /// </remarks>
    public static ManualResetEventSlim ThreadGate { get; } = new(false);

    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        _shutdown = new CancellationTokenSource();
        _timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        _ = ConsumeAsync(_timer, _shutdown.Token);

        s_processExitHandler = PinnedCallbacks.OnProcessExit;
        AppDomain.CurrentDomain.ProcessExit += s_processExitHandler;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        if (s_processExitHandler is { } handler)
        {
            AppDomain.CurrentDomain.ProcessExit -= handler;
            s_processExitHandler = null;
        }

        _shutdown?.Cancel();
        _shutdown?.Dispose();
        _shutdown = null;

        _timer?.Dispose();

        _timer = null;

        StopCount++;
        AppendMarker("stop");

        return Task.CompletedTask;
    }

    /// <summary>
    /// 追加一条卸载顺序标记
    /// </summary>
    /// <param name="line">标记内容</param>
    private static void AppendMarker(string line)
    {
        if (Environment.GetEnvironmentVariable(StopMarkerVariable) is not { Length: > 0 } marker)
        {
            return;
        }

        lock (typeof(PinnedPlugin))
        {
            File.AppendAllText(marker, line + Environment.NewLine);
        }
    }

    /// <summary>
    /// 消费定时器信号，随取消退出
    /// </summary>
    /// <param name="timer">周期定时器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>消费任务</returns>
    private static async Task ConsumeAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                PinnedCallbacks.Ticks++;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }
}

/// <summary>
/// 插件内的静态回调与计数
/// </summary>
/// <remarks>
/// 静态委托用来模拟第三方库或宿主静态事件持有插件方法的情形。
/// </remarks>
public static class PinnedCallbacks
{
    /// <summary>
    /// 定时器触发次数
    /// </summary>
    public static int Ticks;

    /// <summary>
    /// 进程退出处理器
    /// </summary>
    /// <param name="sender">事件源</param>
    /// <param name="args">事件参数</param>
    public static void OnProcessExit(object? sender, EventArgs args) => Ticks++;

    /// <summary>
    /// 阻塞在放行闸门上的入口，供宿主侧起线程制造执行栈根
    /// </summary>
    public static void BlockOnGate() => PinnedPlugin.ThreadGate.Wait();

    /// <summary>
    /// 控制台取消键处理器
    /// </summary>
    /// <param name="sender">事件源</param>
    /// <param name="args">取消参数</param>
    public static void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args) => Ticks++;
}

/// <summary>
/// 插件内的数据传输类型
/// </summary>
/// <remarks>
/// 序列化器把它写进各自的全局元数据缓存，用来验证缓存清理。
/// </remarks>
public sealed class PinnedDto
{
    /// <summary>
    /// 数值
    /// </summary>
    public int Value { get; set; }
}

/// <summary>
/// 带构造参数的数据传输类型
/// </summary>
/// <remarks>
/// 序列化器需要创建器才能反序列化它，创建器会进 Json.NET 的全局创建器缓存。
/// </remarks>
public sealed class PinnedCreatedDto
{
    /// <summary>
    /// 初始化数据传输类型
    /// </summary>
    /// <param name="value">数值</param>
    public PinnedCreatedDto(int value) => Value = value;

    /// <summary>
    /// 数值
    /// </summary>
    public int Value { get; }
}

/// <summary>
/// 插件内的事件监听器
/// </summary>
/// <remarks>
/// 派生自运行时监听器基类，构造函数把自己挂在运行时静态链表上，用来验证锚点能摘除。
/// </remarks>
public sealed class PinnedEventListener : EventListenerBase
{
    /// <inheritdoc />
    protected override void OnEventSourceCreated(EventSourceBase eventSource)
    {
    }
}

/// <summary>
/// 插件内的事件源
/// </summary>
/// <remarks>
/// 派生自运行时事件源基类，构造后进入运行时静态列表，用来验证锚点能移除并释放。
/// </remarks>
public sealed class PinnedEventSource : EventSourceBase
{
    /// <summary>
    /// 写一条事件，确保事件源被运行时完整初始化
    /// </summary>
    public void WriteTick() => WriteEvent(1, PinnedCallbacks.Ticks);
}

/// <summary>
/// 插件内的委托类型
/// </summary>
/// <returns>探测结果</returns>
public delegate object PinnedProbe();
