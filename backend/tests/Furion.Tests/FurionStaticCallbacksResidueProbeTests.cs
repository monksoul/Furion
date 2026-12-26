// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 静态回调残留探针与锚点的测试
/// </summary>
/// <remarks>
/// 探针报告进程级事件里的插件处理器。
/// 锚点清理之后必须报告干净。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionStaticCallbacksResidueProbeTests
{
    /// <summary>
    /// 插件程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化静态回调残留探针测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionStaticCallbacksResidueProbeTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证探针报告默认上下文事件与网络变更事件的插件处理器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_StaticCallbacksHoldPlugin_ReportsLeak_AndAnchorClears(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var loadContext = new AssemblyLoadContext("static-callbacks-probe", isCollectible: true);
        Func<AssemblyLoadContext, AssemblyName, Assembly?>? onResolving = null;
        NetworkAddressChangedEventHandler? onNetwork = null;
        RefreshEventHandler? onRefreshed = null;
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            onResolving = (Func<AssemblyLoadContext, AssemblyName, Assembly?>)Delegate.CreateDelegate(
                typeof(Func<AssemblyLoadContext, AssemblyName, Assembly?>),
                callbacks.GetMethod("OnResolving")!);
            onNetwork = (NetworkAddressChangedEventHandler)Delegate.CreateDelegate(
                typeof(NetworkAddressChangedEventHandler),
                callbacks.GetMethod("OnNetworkAddressChanged")!);
            onRefreshed = (RefreshEventHandler)Delegate.CreateDelegate(
                typeof(RefreshEventHandler),
                callbacks.GetMethod("OnRefreshed")!);

            AssemblyLoadContext.Default.Resolving += onResolving;
            NetworkChange.NetworkAddressChanged += onNetwork;
            TypeDescriptor.Refreshed += onRefreshed;

            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("static-callbacks-probe", assembly, loadContext, services);
            var probe = new FurionStaticCallbacksResidueProbe();
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);

            var leak = probe.Inspect("static-callbacks-probe", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.StaticCallbacks);
            await Assert.That(leak.Detail).Contains("AssemblyLoadContext");
            await Assert.That(leak.Detail).Contains("NetworkChange");

            new FurionStaticCallbackAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("static-callbacks-probe", weakContext)).IsNull();
        }
        finally
        {
            if (onResolving is not null)
            {
                AssemblyLoadContext.Default.Resolving -= onResolving;
            }

            if (onNetwork is not null)
            {
                NetworkChange.NetworkAddressChanged -= onNetwork;
            }

            if (onRefreshed is not null)
            {
                TypeDescriptor.Refreshed -= onRefreshed;
            }

            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证静态回调探针在宿主已注册时可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Host_RegistersStaticCallbacksProbe(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var app = TestHelpers.CreateApp();

        var probes = app.App.Services.GetServices<IFurionPluginResidueProbe>().Select(static probe => probe.Source).ToArray();

        await Assert.That(probes).Contains(FurionPluginResidueSources.StaticCallbacks);
    }
}
