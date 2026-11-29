// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.TestPlugin.Dependency;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.InteropServices;

namespace Furion.TestPlugin;

/// <summary>
/// 运行时验收用的测试插件入口
/// </summary>
/// <remarks>
/// 启动时订阅生命周期事件，并在插件目录写 started.txt 标记文件。
/// 插件目录里存在 fail-marker 时启动失败，存在 stop-fail-marker 时停止失败。
/// 存在 dispose-fail-marker 时释放失败。
/// 环境变量 FURION_TESTPLUGIN_STOP_GATE 指向门目录时，停止先写 entered-stop.txt 再等到 release-stop 出现。
/// 端点与后台服务在 <see cref="FurionTestPluginModule"/> 里注册。
/// </remarks>
public sealed class FurionTestPlugin : IFurionPlugin, IAsyncDisposable
{
    /// <summary>
    /// 收到的生命周期事件数
    /// </summary>
    private int _eventCount;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">context 为 null 时抛出</exception>
    /// <exception cref="InvalidOperationException">插件目录存在 fail-marker 时抛出</exception>
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Resources.Register(new SequenceResource());
        _ = context.Services.GetRequiredService<ContainerDisposeProbe>();
        var directory = PluginDirectory();
        if (File.Exists(Path.Combine(directory, "fail-marker")))
        {
            throw new InvalidOperationException("fail-marker present.");
        }

        File.WriteAllText(Path.Combine(directory, "started.txt"), DependencyHelper.Greet());

        try
        {
            context.EventBus.Subscribe<TestLifecycleEvent>((_, _) =>
            {
                Interlocked.Increment(ref _eventCount);
                return Task.CompletedTask;
            });
        }
        catch (NotSupportedException)
        {
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">context 为 null 时抛出</exception>
    /// <exception cref="InvalidOperationException">插件目录存在 stop-fail-marker 时抛出</exception>
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var directory = PluginDirectory();
        if (File.Exists(Path.Combine(directory, "stop-fail-marker")))
        {
            throw new InvalidOperationException("stop-fail-marker present.");
        }

        var gate = Environment.GetEnvironmentVariable("FURION_TESTPLUGIN_STOP_GATE");
        if (!string.IsNullOrWhiteSpace(gate))
        {
            Directory.CreateDirectory(gate);
            File.WriteAllText(Path.Combine(gate, "entered-stop.txt"), "entered");
            var release = Path.Combine(gate, "release-stop");
            var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(30).TotalMilliseconds;
            while (!File.Exists(release) && Environment.TickCount64 < deadline)
            {
                Thread.Sleep(20); // furion-wait-discipline-ignore: bounded gate wait inside a 30s deadline loop | 为何有界: 等待有显式上限与取消令牌，超时即失败
            }
        }

        File.WriteAllText(Path.Combine(directory, "stopped.txt"), "stopped");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">插件目录存在 dispose-fail-marker 时抛出</exception>
    public ValueTask DisposeAsync()
    {
        var directory = PluginDirectory();
        if (File.Exists(Path.Combine(directory, "dispose-fail-marker")))
        {
            throw new InvalidOperationException("dispose-fail-marker present.");
        }

        File.WriteAllText(Path.Combine(directory, "disposed.txt"), "disposed");
        File.AppendAllText(Path.Combine(directory, "sequence-marker.txt"), "entry;");
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 验证卸载释放顺序的可释放资源
    /// </summary>
    /// <remarks>
    /// Dispose 时向插件目录的 sequence-marker.txt 追加 resource 段。
    /// 宿主按写入顺序检查各资源的释放次序。
    /// 存在 resource-cancel-marker 时 Dispose 抛出取消异常。
    /// </remarks>
    private sealed class SequenceResource : IDisposable
    {
        /// <inheritdoc />
        /// <exception cref="OperationCanceledException">插件目录存在 resource-cancel-marker 时抛出</exception>
        public void Dispose()
        {
            if (File.Exists(Path.Combine(PluginDirectory(), "resource-cancel-marker")))
            {
                throw new OperationCanceledException("resource-cancel-marker present.");
            }

            File.AppendAllText(Path.Combine(PluginDirectory(), "sequence-marker.txt"), "resource;");
        }
    }

    /// <summary>
    /// 测试插件发布的生命周期事件
    /// </summary>
    /// <remarks>
    /// 不带任何数据，插件安装和卸载等阶段各发布一次。
    /// 宿主用它检查事件是否齐全。
    /// </remarks>
    private sealed record TestLifecycleEvent;

    /// <summary>
    /// 调用系统原生库，检查非托管调用链是否可用
    /// </summary>
    /// <returns>系统返回的非负整数</returns>
    public static ulong ProbeNativeCall()
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsTickCount();
        }

        return OperatingSystem.IsMacOS() ? (ulong)MacProcessId() : (ulong)LinuxProcessId();
    }

    /// <summary>
    /// 读取 Windows 系统启动毫秒数
    /// </summary>
    /// <returns>系统启动以来的毫秒数</returns>
    [DllImport("kernel32.dll", EntryPoint = "GetTickCount64")]
    private static extern ulong WindowsTickCount();

    /// <summary>
    /// 读取 Linux 进程标识
    /// </summary>
    /// <returns>进程标识</returns>
    [DllImport("libc", EntryPoint = "getpid")]
    private static extern int LinuxProcessId();

    /// <summary>
    /// 读取 macOS 进程标识
    /// </summary>
    /// <returns>进程标识</returns>
    [DllImport("libSystem", EntryPoint = "getpid")]
    private static extern int MacProcessId();

    /// <summary>
    /// 两数相加
    /// </summary>
    /// <param name="left">加数</param>
    /// <param name="right">加数</param>
    /// <returns>两数之和</returns>
    public static int Add(int left, int right) => left + right;

    /// <summary>
    /// 获取插件安装目录
    /// </summary>
    /// <returns>安装目录</returns>
    private static string PluginDirectory() => Path.GetDirectoryName(typeof(FurionTestPlugin).Assembly.Location)!;
}
