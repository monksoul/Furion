// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Collections;
using System.Linq.Expressions;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 真实插件被外部钉住后经锚点清理当场回收的验收
/// </summary>
/// <remarks>
/// 用例装载一个真实插件包，再从宿主侧制造典型钉住。
/// 进程级静态事件与表达式工厂缓存各一类，卸载后必须清干净。
/// 卸载时锚点依次清理这些钉住，装载上下文必须在限时内回收，不需要重启宿主。
/// 插件自身的周期定时器在 StopAsync 里释放，属于插件应尽的义务。
/// </remarks>
public sealed class FurionPinnedPluginUnloadTests
{
    /// <summary>
    /// 验收插件标识
    /// </summary>
    private const string PluginId = "pinned-plugin";

    /// <summary>
    /// 验证被三类外部钉住的真实插件经锚点清理后无需重启即可回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task PinnedPlugin_UninstallsWithoutRestart_AfterAnchorsClearExternalPins(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var stopMarker = Path.Combine(contentRoot, "pinned-stop.marker");
        Environment.SetEnvironmentVariable("FURION_PINNED_STOP_MARKER", stopMarker);
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await FurionViewsPluginTestHost.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            for (var attempt = 0; attempt < 40 && pluginHost.GetAssembly(PluginId) is null; attempt++)
            {
                await Task.Delay(250, cancellationToken);
            }

            await Assert.That(pluginHost.GetAssembly(PluginId)).IsNotNull();
            var loadContextReference = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);
            var loadContext = (AssemblyLoadContext)loadContextReference.Target!;

            var assembly = pluginHost.GetAssembly(PluginId)!;
            var dtoType = assembly.GetType("Furion.Tests.PinnedPlugin.PinnedCreatedDto", throwOnError: true)!;
            var callbacks = assembly.GetType("Furion.Tests.PinnedPlugin.PinnedCallbacks", throwOnError: true)!;

            var delegateType = assembly.GetType("Furion.Tests.PinnedPlugin.PinnedProbe", throwOnError: true)!;
            var handler = (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), callbacks.GetMethod("OnProcessExit")!);
            AppDomain.CurrentDomain.ProcessExit += handler;
            var lambda = Expression.Lambda(delegateType, Expression.Constant("probe", typeof(object)), []);
            _ = lambda.Compile();
            _ = dtoType;

            await Assert.That(ReadProcessExitHandlers()).Contains(handler);

            assembly = null!;
            dtoType = null!;
            delegateType = null!;
            lambda = null!;
            callbacks = null!;
            handler = null!;
            loadContext = null;
            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await TestHelpers.WaitForUnloadAsync(loadContextReference, TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(loadContextReference.IsAlive).IsFalse().Because("The plugin load context must be collected after anchors clear external pins; a restart should not be required.");
            File.AppendAllText(stopMarker, "collected" + Environment.NewLine);
            var sequence = File.ReadAllLines(stopMarker);
            await Assert.That(sequence).IsEquivalentTo(["stop", "collected"], CollectionOrdering.Matching);
            await Assert.That(ReadProcessExitHandlers()).DoesNotContain(handler);
            if (loadContextReference.Target is AssemblyLoadContext surviving)
            {
                await Assert.That(ReadJsonNetCreatorKeys()).DoesNotContain(key => FurionCacheReflection.KeyReferencesContext(key, surviving));
            }

            await Assert.That(pluginHost.GetAssembly(PluginId)).IsNull();
            await Assert.That(registry.Find(PluginId)).IsNull();
        }
        finally
        {
            Environment.SetEnvironmentVariable("FURION_PINNED_STOP_MARKER", null);
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证插件自己留托管线程时上下文确实回收不了，线程退出后才能回收
    /// </summary>
    /// <remarks>
    /// 负向安全网用例。
    /// 锚点只清宿主侧缓存，插件自己起的线程构成执行栈根，只能等线程退出或重启。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task LeakedPluginThread_KeepsLoadContextAlive_UntilThreadExits(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        Environment.SetEnvironmentVariable("FURION_PINNED_LEAK_THREAD", "1");
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await FurionViewsPluginTestHost.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            for (var attempt = 0; attempt < 40 && pluginHost.GetAssembly(PluginId) is null; attempt++)
            {
                await Task.Delay(250, cancellationToken);
            }

            var assembly = pluginHost.GetAssembly(PluginId)!;
            var pluginType = assembly.GetType("Furion.Tests.PinnedPlugin.PinnedPlugin", throwOnError: true)!;
            var gate = pluginType.GetProperty("ThreadGate", BindingFlags.Static | BindingFlags.Public)!.GetValue(null)!;
            var callbacksType = assembly.GetType("Furion.Tests.PinnedPlugin.PinnedCallbacks", throwOnError: true)!;
            var start = (ThreadStart)Delegate.CreateDelegate(typeof(ThreadStart), callbacksType.GetMethod("BlockOnGate")!);
            var thread = new Thread(start) { IsBackground = true, Name = "pinned-plugin-leak" };
            thread.Start();
            var loadContextReference = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);

            assembly = null!;
            pluginType = null!;
            callbacksType = null!;
            start = null!;
            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken); // furion-wait-discipline-ignore: fixed observation window that the pinned load context is not collected, not a wait for a condition to become true | 为何有界: 5 秒观察窗上界，随后 10 秒 Join 与用例级超时兜底

            await Assert.That(loadContextReference.IsAlive).IsTrue().Because("A plugin-owned thread still running plugin code must keep the load context alive; anchors cannot clear execution stack roots.");

            gate.GetType().GetMethod("Set", Type.EmptyTypes)!.Invoke(gate, null);
            await Assert.That(thread.Join(TimeSpan.FromSeconds(10))).IsTrue().Because("the plugin thread must exit after the gate is released");
            thread = null!;
            await TestHelpers.WaitForUnloadAsync(loadContextReference, TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(loadContextReference.IsAlive).IsFalse().Because("Once the plugin thread exits, the load context must be collected without restarting the host.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("FURION_PINNED_LEAK_THREAD", null);
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 读取进程退出事件的处理器快照
    /// </summary>
    /// <returns>处理器数组</returns>
    private static Delegate[] ReadProcessExitHandlers()
    {
        var handlers = new List<Delegate>();
        foreach (var field in typeof(AppDomain).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (typeof(Delegate).IsAssignableFrom(field.FieldType) && field.GetValue(AppDomain.CurrentDomain) is Delegate value)
            {
                handlers.AddRange(value.GetInvocationList());
            }
        }

        return [.. handlers];
    }

    /// <summary>
    /// 读取 Json.NET 创建器缓存的键快照
    /// </summary>
    /// <returns>缓存键数组</returns>
    private static object[] ReadJsonNetCreatorKeys()
    {
        var hostType = typeof(Newtonsoft.Json.JsonConvert).Assembly.GetType("Newtonsoft.Json.Serialization.JsonTypeReflector", throwOnError: true)!;
        var store = hostType.GetField("CreatorCache", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
        if (store is null)
        {
            return [];
        }

        var concurrent = store.GetType().GetField("_concurrentStore", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(store) as IDictionary;
        return concurrent is null ? [] : [.. concurrent.Keys.Cast<object>()];
    }
}
