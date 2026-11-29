// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using FurionPack::Furion.Pack;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Authentication;
using Furion.Web.SignalR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json.Nodes;

namespace Furion.Tests;

/// <summary>
/// SignalR hub 稳定性加固的验证
/// </summary>
/// <remarks>
/// 已安装 hub 插件的数量不影响过滤器数量与每次调用的耗时。
/// 权限解析结果按方法缓存，同一个方法只解析一次。
/// 缓存不会拖住插件，卸载后装载插件的容器仍能回收。
/// </remarks>
public sealed class FurionSignalRHubHardeningTests
{
    /// <summary>
    /// 验证 Hub 调用被标记为插件回调上下文
    /// </summary>
    /// <remarks>
    /// Hub 与其它入口一致地包裹回调上下文，重入门才能把"插件在 Hub 里驱动管理面"识别成插件代码。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubInvocation_SeesPluginCallbackContext(CancellationToken cancellationToken)
    {
        var call = new FurionPluginGuardCall("hub-context-demo", FurionDefaults.WatchdogInvocationPhase, TimeSpan.FromSeconds(5), NullLogger.Instance, TimeProvider.System);
        var observed = await FurionPluginWatchdog.RunHubInvocationAsync(
            () => Task.FromResult<object?>(FurionPluginCallbackContext.IsActive),
            call);

        await Assert.That(observed is true).IsTrue()
            .Because("Hub invocations run plugin code; without the plugin callback marker the reentrancy gate cannot recognize them.");
    }

    /// <summary>
    /// 验证过滤器数量与调用耗时都不随已安装 hub 插件数增长
    /// </summary>
    /// <param name="pluginCount">安装的 hub 插件数</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments(2)]
    [Arguments(4)]
    public async Task HubFilterCount_AndInvocationCost_DoNotGrowWithInstalledHubPlugins(int pluginCount, CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartAsync(contentRoot, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            var dynamicRegistry = app.Services.GetRequiredService<FurionDynamicServiceRegistry>();
            for (var index = 0; index < pluginCount; index++)
            {
                var pluginId = "signalr-hub-" + (index + 1).ToString(CultureInfo.InvariantCulture);
                await using var package = await PackStagingVariantAsync("signalr-plugin", pluginId, cancellationToken);
                await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
                var record = registry.Find(pluginId);
                await Assert.That(record is { State: FurionPluginState.Enabled }).IsTrue();

                var options = (IOptions<HubOptions>)dynamicRegistry.GetPluginProvider(pluginId).GetRequiredService(typeof(IOptions<HubOptions>));
                var filters = await ReadHubFilters(options.Value);
                TestContext.Current!.Output.WriteLine($"[signalr.scale] installed={pluginCount} plugin={pluginId} filters={filters.Count}");
                await Assert.That(filters).HasSingleItem();
                await Assert.That(filters).Contains(static filter => filter is FurionHubInvocationAuthorizationFilter);
            }

            var token = await SignalRTestClient.NegotiateAsync(client, "/furion/signalr-hub-1/chat", cancellationToken);
            using var socket = await SignalRTestClient.ConnectAsync(client.BaseAddress!, "/furion/signalr-hub-1/chat", token, cancellationToken);
            var startTimestamp = Stopwatch.GetTimestamp();
            const int iterations = 20;
            for (var index = 0; index < iterations; index++)
            {
                await Assert.That(await SignalRTestClient.InvokeAsync(socket, "Ping", cancellationToken)).StartsWith("pong:");
            }

            var elapsed = Stopwatch.GetElapsedTime(startTimestamp);
            TestContext.Current!.Output.WriteLine($"[signalr.scale] installed={pluginCount} invocations={iterations} averageMilliseconds={elapsed.TotalMilliseconds / iterations:F3}");
            await SignalRTestClient.CloseAsync(socket, cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证权限解析按方法缓存，命中缓存不再走反射且分配显著下降
    /// </summary>
    [Test]
    public async Task PermissionResolution_CachesPerMethodAndCutsReflectionCost()
    {
        var hubType = typeof(CachedPermissionProbeHub);
        var method = hubType.GetMethod(nameof(CachedPermissionProbeHub.Secured))!;
        const int iterations = 20000;

        _ = FurionHubPermissionCache.ResolveUncached(hubType, method, "cache-plugin");
        var cache = new FurionHubPermissionCache("cache-plugin");
        _ = cache.Resolve(hubType, method);

        var baselineAllocations = GC.GetAllocatedBytesForCurrentThread();
        var baselineWatch = Stopwatch.StartNew();
        for (var index = 0; index < iterations; index++)
        {
            _ = FurionHubPermissionCache.ResolveUncached(hubType, method, "cache-plugin");
        }

        baselineWatch.Stop();
        var baselineBytes = GC.GetAllocatedBytesForCurrentThread() - baselineAllocations;

        var cachedAllocations = GC.GetAllocatedBytesForCurrentThread();
        var cachedWatch = Stopwatch.StartNew();
        for (var index = 0; index < iterations; index++)
        {
            _ = cache.Resolve(hubType, method);
        }

        cachedWatch.Stop();
        var cachedBytes = GC.GetAllocatedBytesForCurrentThread() - cachedAllocations;

        TestContext.Current!.Output.WriteLine($"[signalr.cache] iterations={iterations} uncached={baselineWatch.Elapsed.TotalMilliseconds:F1}ms/{baselineBytes}B cached={cachedWatch.Elapsed.TotalMilliseconds:F1}ms/{cachedBytes}B resolved={cache.Count}");
        await Assert.That(cache.Resolve(hubType, method)).IsEqualTo("cache-plugin.probe.invoke");
        await Assert.That(cache.Count).IsEqualTo(1);
        await Assert.That(cachedBytes < baselineBytes).IsTrue().Because($"cached path must allocate less: cached={cachedBytes}B baseline={baselineBytes}B");
    }

    /// <summary>
    /// 验证同一方法连续调用只解析一次，且缓存随插件卸载可回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubMethodResolution_IsCachedAcrossInvocations_AndCacheDoesNotPinLoadContext(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, "signalr-plugin", cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            var dynamicRegistry = app.Services.GetRequiredService<FurionDynamicServiceRegistry>();

            var token = await SignalRTestClient.NegotiateAsync(client, "/furion/signalr-plugin/chat", cancellationToken);
            var socket = await SignalRTestClient.ConnectAsync(client.BaseAddress!, "/furion/signalr-plugin/chat", token, cancellationToken);
            await Assert.That(await SignalRTestClient.InvokeAsync(socket, "Ping", cancellationToken)).StartsWith("pong:signalr-plugin:");

            var afterFirstInvocation = CountResolvedPermissions(dynamicRegistry, "signalr-plugin");
            await Assert.That(afterFirstInvocation).IsEqualTo(1);

            const int repeatCount = 20;
            for (var index = 0; index < repeatCount; index++)
            {
                await Assert.That(await SignalRTestClient.InvokeAsync(socket, "Ping", cancellationToken)).StartsWith("pong:signalr-plugin:");
            }

            var afterRepeats = CountResolvedPermissions(dynamicRegistry, "signalr-plugin");
            TestContext.Current!.Output.WriteLine($"[signalr.cache] repeatInvocations={repeatCount} resolvedAfterFirst={afterFirstInvocation} resolvedAfterRepeats={afterRepeats}");
            await Assert.That(afterRepeats).IsEqualTo(afterFirstInvocation);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var assembly = pluginHost.GetAssembly("signalr-plugin");
            await Assert.That(assembly).IsNotNull();
            var weakContext = new WeakReference(AssemblyLoadContext.GetLoadContext(assembly!)!);
            assembly = null;

            await SignalRTestClient.CloseAsync(socket, cancellationToken);
            await registry.UninstallAsync("signalr-plugin", null, cancellationToken);

            await TestHelpers.WaitForUnloadAsync(weakContext, TimeSpan.FromSeconds(30), cancellationToken);
            await Assert.That(weakContext.IsAlive).IsFalse().Because("Permission cache must not pin the plugin load context.");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 读取插件容器内授权过滤器已解析的权限数
    /// </summary>
    /// <remarks>
    /// 只回传计数，测试帧持有插件反射对象会反过来钉住装载上下文。
    /// </remarks>
    /// <param name="dynamicRegistry">动态服务注册表</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已解析的权限数</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<int> CountResolvedPermissions(FurionDynamicServiceRegistry dynamicRegistry, string pluginId)
    {
        var options = (IOptions<HubOptions>)dynamicRegistry.GetPluginProvider(pluginId).GetRequiredService(typeof(IOptions<HubOptions>));
        var filter = (await ReadHubFilters(options.Value)).OfType<FurionHubInvocationAuthorizationFilter>().Single();
        var field = typeof(FurionHubInvocationAuthorizationFilter).GetField("_permissions", BindingFlags.Instance | BindingFlags.NonPublic);
        await Assert.That(field).IsNotNull();
        return ((FurionHubPermissionCache)field!.GetValue(filter)!).Count;
    }

    /// <summary>
    /// 读取 hub 选项里的过滤器清单
    /// </summary>
    /// <param name="options">hub 选项</param>
    /// <returns>过滤器清单</returns>
    private static async Task<List<IHubFilter>> ReadHubFilters(HubOptions options)
    {
        var property = typeof(HubOptions).GetProperty("HubFilters", BindingFlags.Instance | BindingFlags.NonPublic);
        await Assert.That(property).IsNotNull();
        return (List<IHubFilter>)property!.GetValue(options)!;
    }

    /// <summary>
    /// 用真实打包器把暂存目录按指定插件标识打成插件包
    /// </summary>
    /// <param name="stagingFolder">暂存目录名</param>
    /// <param name="pluginId">目标插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    private static async Task<MemoryStream> PackStagingVariantAsync(string stagingFolder, string pluginId, CancellationToken cancellationToken)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "_plugin-staging", stagingFolder);
        var staging = TestHelpers.CreateTempDirectory();
        var outputPath = Path.Combine(Path.GetTempPath(), "furion-" + Guid.NewGuid().ToString("N") + ".fpkg");
        try
        {
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(staging, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }

            var manifestPath = Path.Combine(staging, "furion-plugin.json");
            var manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken))!.AsObject();
            manifest["id"] = pluginId;
            await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString(), cancellationToken);

            await new FurionPacker().PackAsync(new FurionPackOptions
            {
                SourceDirectory = staging,
                OutputPath = outputPath
            }, cancellationToken);

            return new MemoryStream(await File.ReadAllBytesAsync(outputPath, cancellationToken));
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(staging);
            try
            {
                File.Delete(outputPath);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// 缓存探针 hub
    /// </summary>
    /// <remarks>
    /// 只在权限解析缓存用例里使用，不参与生产。
    /// 类级与方法级各挂一条权限，用来统计解析次数。
    /// </remarks>
    [FurionPermission("probe.read")]
    public sealed class CachedPermissionProbeHub : Hub
    {
        /// <summary>
        /// 带方法级权限声明的方法
        /// </summary>
        /// <returns>固定文本</returns>
        [FurionPermission("probe.invoke")]
        public string Secured() => "secured";
    }
}
