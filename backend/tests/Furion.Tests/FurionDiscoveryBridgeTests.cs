// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 发现桥登记与退役的并发测试
/// </summary>
public sealed class FurionDiscoveryBridgeTests
{
    /// <summary>
    /// 验证最后一个登记句柄释放后才注销来源
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterSource_SameEntry_ReleasesOnlyAfterLastHandle(CancellationToken cancellationToken)
    {
        var hub = new FurionDiscoveryHub();
        var source = FurionDiscoverySource.FromPluginAssembly("shared-source", typeof(FurionDiscoveryBridgeTests).Assembly);
        using var first = await hub.RegisterSourceAsync(source);
        using var second = await hub.RegisterSourceAsync(source);

        first.Dispose();
        await Assert.That(hub.GetSources("shared-source")).IsNotEmpty();
        second.Dispose();
        await Assert.That(hub.GetSources("shared-source")).IsEmpty();
        await hub.DrainDeferredRetirementsAsync(cancellationToken);
    }

    /// <summary>
    /// 验证登记途中的退役不会留下来源
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterAsync_RetiredWhileLoading_LeavesNoSource(CancellationToken cancellationToken)
    {
        var hub = new FurionDiscoveryHub();
        var loadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLoad = new ManualResetEventSlim(false);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("bridge-block",
            load: _ =>
            {
                loadStarted.TrySetResult();
                releaseLoad.Wait(TimeSpan.FromSeconds(5));
                return null;
            },
            contractType: typeof(IBridgeMarker)));
        var bridge = new FurionPluginDiscoveryBridge(hub, TimeProvider.System);
        var record = new FurionPluginRecord
        {
            PluginId = "bridge-plugin",
            Manifest = TestHelpers.Manifest("bridge-plugin"),
            State = FurionPluginState.Enabled,
            InstallPath = "p",
            InstalledAtUtc = DateTimeOffset.UtcNow
        };

        var register = bridge.RegisterAsync(record, typeof(FurionDiscoveryBridgeTests).Assembly);
        await loadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        bridge.Retire(record.PluginId, FurionDiscoveryRetireReason.Uninstalled);
        releaseLoad.Set();
        _ = await register.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        await Assert.That(hub.GetSources(record.PluginId)).IsEmpty();
        await hub.DrainDeferredRetirementsAsync(cancellationToken);
    }

    /// <summary>
    /// 发现桥测试标记契约
    /// </summary>
    private interface IBridgeMarker;

    /// <summary>
    /// 发现桥测试标记实现
    /// </summary>
    private sealed class BridgeMarker : IBridgeMarker;
}
