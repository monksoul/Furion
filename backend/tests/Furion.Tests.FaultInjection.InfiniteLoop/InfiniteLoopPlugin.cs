// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests.FaultInjection.InfiniteLoop;

/// <summary>
/// 死循环插件
/// </summary>
/// <remarks>
/// 启动后进入不检查取消的 CPU 忙等，看门狗超时后放弃激活。
/// 看门狗是监视激活超时的守护机制，超时后不再等待插件启动。
/// 托管线程无法从外部终止，本插件只在子进程演练，宿主退出时线程由操作系统回收。
/// </remarks>
public sealed class InfiniteLoopPlugin : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        while (true) // furion-wait-discipline-ignore: 故障注入载荷刻意死循环 | 为何有界: 由测试限时取消与进程终止兜底
        {
            Thread.SpinWait(100000);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
