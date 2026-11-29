// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;

namespace Furion.Tests.FaultInjection.ExceptionStorm;

/// <summary>
/// 异常风暴插件
/// </summary>
/// <remarks>
/// 启动后开后台任务持续抛异常并自己吞掉，停止时取消任务。
/// 用来验证插件内部异常不扩散到宿主，卸载能干净结束后台任务。
/// </remarks>
public sealed class ExceptionStormPlugin : IFurionPlugin, IAsyncDisposable
{
    /// <summary>
    /// 风暴任务取消源
    /// </summary>
    private CancellationTokenSource? _cts;

    /// <summary>
    /// 风暴后台任务
    /// </summary>
    private Task? _storm;

    /// <summary>
    /// 已抛出并被本插件自己吞掉的异常数
    /// </summary>
    /// <remarks>
    /// 测试读它确认风暴真的发生过，而不是后台任务一次都没跑。
    /// </remarks>
    public static int ExceptionCount { get; private set; }

    /// <summary>
    /// 事件处理器抛出异常的累计次数
    /// </summary>
    /// <remarks>
    /// 由大脑的事件总线调用，抛出后由总线隔离并计为投递失败。
    /// </remarks>
    public static int EventFaultCount => Volatile.Read(ref s_eventFaultCount);

    /// <summary>
    /// 事件处理器抛出异常的累计次数存储
    /// </summary>
    private static int s_eventFaultCount;

    /// <summary>
    /// 把异常计数清零
    /// </summary>
    public static void ResetCount()
    {
        ExceptionCount = 0;
        Volatile.Write(ref s_eventFaultCount, 0);
    }

    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        context.EventBus.Subscribe<FurionPluginActivatedEvent>((_, _) =>
        {
            Interlocked.Increment(ref s_eventFaultCount);
            throw new InvalidOperationException("Fault injection: event handler throws.");
        });

        _cts = new CancellationTokenSource();
        _storm = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    throw new InvalidOperationException("Fault injection: exception storm.");
                }
                catch
                {
                    ExceptionCount++;
                }

                await Task.Delay(10, _cts.Token);
            }
        }, _cts.Token);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        _cts?.Cancel();
        if (_storm is not null)
        {
            try
            {
                await _storm.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _cts?.Dispose();
        return ValueTask.CompletedTask;
    }
}
