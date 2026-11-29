// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 检查发现装载路径异步化与同步信号限时释放
/// </summary>
/// <remarks>
/// 单类型装载超时只跳过这个类型，同步信号不被同步阻塞长期占用。
/// </remarks>
public sealed class FurionDiscoveryAsyncLoadTests
{
    /// <summary>
    /// 单类型装载挂死超时后跳过并释放同步信号，后续来源可登记
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterSource_HangingLoadTimesOut_ReleasesGate(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                StartupTimeout = TimeSpan.FromSeconds(2),
            },
        };
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions());
        var hub = new FurionDiscoveryHub(store: store, options: options);

        var loadStarted = new ManualResetEventSlim(false);
        var releaseLoad = new ManualResetEventSlim(false);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("async-load",
            load: _ =>
            {
                loadStarted.Set();
                releaseLoad.Wait(TimeSpan.FromSeconds(10));
                return null;
            },
            contractType: typeof(IAsyncLoadMarker),
            activatesPluginAtLoad: true));

        var source = new FurionDiscoverySource("src-1", "plugin-1", typeof(LoadedMarkerType).Assembly, "fp-1");
        var registerTask = hub.RegisterSourceAsync(source);

        await Assert.That(loadStarted.Wait(TimeSpan.FromSeconds(5), cancellationToken)).IsTrue();

        var completed = await Task.WhenAny(registerTask, Task.Delay(TimeSpan.FromSeconds(8), cancellationToken));
        await Assert.That(completed).IsSameReferenceAs(registerTask);

        var registration = await registerTask;
        await Assert.That(registration.Failed >= 1).IsTrue();

        releaseLoad.Set();

        var second = await hub.RegisterSourceAsync(new FurionDiscoverySource("src-2", "plugin-2", typeof(LoadedMarkerType).Assembly, "fp-2"))
            .WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(second.Registered).IsTrue();
    }

    /// <summary>
    /// 参与异步装载匹配的标记契约
    /// </summary>
    private interface IAsyncLoadMarker;

    /// <summary>
    /// 参与异步装载匹配的标记实现类型
    /// </summary>
    private sealed class LoadedMarkerType : IAsyncLoadMarker;
}
