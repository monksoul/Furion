// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Hosting.Mvc.Views;
using Furion.Plugins.Runtime;
using MeterInstrumentBase = System.Diagnostics.Metrics.Instrument;
using MeterListenerBase = System.Diagnostics.Metrics.MeterListener;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Metrics;
using System.Diagnostics.Tracing;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Furion.Tests;

/// <summary>
/// 缓存锚点与释放器的测试集合
/// </summary>
/// <remarks>
/// 覆盖上下文校验、逐锚点调用、失败与挂死隔离、缺失目标上报与归属判定。
/// JSON 与 MVC 用例在可回收上下文里装载插件，卸载后确认上下文被回收。
/// 本类用例串行执行。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionCacheAnchorTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 创建缓存锚点测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionCacheAnchorTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 通用清扫用例点名的探测类型全名
    /// </summary>
    private const string StaticSweepProbeTypeName = "Furion.Tests.FurionCacheAnchorTests+StaticSweepProbe";

    /// <summary>
    /// 构造带清扫目标配置的服务容器
    /// </summary>
    /// <param name="target">清扫目标，写成 .NET 类型名</param>
    /// <returns>服务容器</returns>
    private static ServiceProvider BuildSweepServices(string target)
    {
        var options = new FurionOptions
        {
            CacheEviction = new FurionCacheEvictionOptions { StaticSweepTargets = [target] }
        };
        return new ServiceCollection().AddSingleton(options).BuildServiceProvider();
    }

    /// <summary>
    /// 供通用清扫用例使用的静态缓存宿主
    /// </summary>
    public static class StaticSweepProbe
    {
        /// <summary>
        /// 静态缓存条目
        /// </summary>
        public static readonly ConcurrentDictionary<object, object?> Entries = new();
    }

    /// <summary>
    /// 读取插件夹具的静态计数
    /// </summary>
    /// <param name="callbacks">夹具回调类型</param>
    /// <returns>当前计数</returns>
    private static int ReadFixtureCount(Type callbacks) => (int)callbacks.GetField("Count")!.GetValue(null)!;

    /// <summary>
    /// 判断对象图是否仍引用指定装载上下文
    /// </summary>
    /// <param name="root">对象图根</param>
    /// <param name="context">装载上下文</param>
    /// <returns>仍引用返回真</returns>
    private static bool ReferencesLoadContext(object root, AssemblyLoadContext context)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Queue<(object Node, int Depth)>();
        pending.Enqueue((root, 0));
        while (pending.Count > 0)
        {
            var (node, depth) = pending.Dequeue();
            if (depth > 3 || !seen.Add(node))
            {
                continue;
            }

            switch (node)
            {
                case Type type:
                    if (FurionCacheReflection.KeyReferencesContext(type, context))
                    {
                        return true;
                    }

                    continue;
                case Assembly assembly:
                    if (FurionCacheReflection.KeyReferencesContext(assembly, context))
                    {
                        return true;
                    }

                    continue;
                case string or IConvertible:
                    continue;
            }

            if (node is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (entry.Key is { } key)
                    {
                        if (FurionCacheReflection.KeyReferencesContext(key, context))
                        {
                            return true;
                        }

                        pending.Enqueue((key, depth + 1));
                    }

                    if (entry.Value is { } entryValue)
                    {
                        pending.Enqueue((entryValue, depth + 1));
                    }
                }

                continue;
            }

            foreach (var field in node.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object? value;
                try
                {
                    value = field.GetValue(node);
                }
                catch (Exception)
                {
                    continue;
                }

                if (value is not null)
                {
                    pending.Enqueue((value, depth + 1));
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 读取控制台取消键事件的处理器快照
    /// </summary>
    /// <returns>处理器数组</returns>
    private static Delegate[] ReadConsoleCancelHandlers()
    {
        var handlers = new List<Delegate>();
        foreach (var hostType in new[] { typeof(Console), typeof(Console).Assembly.GetType("System.ConsolePal") })
        {
            if (hostType is null)
            {
                continue;
            }

            foreach (var field in hostType.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (typeof(Delegate).IsAssignableFrom(field.FieldType) && field.GetValue(null) is Delegate value)
                {
                    handlers.AddRange(value.GetInvocationList());
                }
            }
        }

        return [.. handlers];
    }

    /// <summary>
    /// 读取默认装载上下文的程序集解析处理器快照
    /// </summary>
    /// <returns>处理器数组</returns>
    private static Delegate[] ReadDefaultContextResolvingHandlers()
    {
        var field = typeof(AssemblyLoadContext).GetField("_resolving", BindingFlags.Instance | BindingFlags.NonPublic);
        return field?.GetValue(AssemblyLoadContext.Default) is Delegate value
            ? value.GetInvocationList()
            : [];
    }

    /// <summary>
    /// 读取网络变更事件的订阅处理器快照
    /// </summary>
    /// <returns>处理器数组</returns>
    private static Delegate[] ReadNetworkChangeHandlers()
    {
        var handlers = new List<Delegate>();
        var hostType = Type.GetType("System.Net.NetworkInformation.NetworkChange, System.Net.NetworkInformation", throwOnError: false);
        if (hostType is null)
        {
            return [];
        }

        foreach (var field in hostType.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
        {
            if (field.GetValue(null) is not IDictionary dictionary)
            {
                continue;
            }

            foreach (var key in dictionary.Keys)
            {
                if (key is Delegate handler)
                {
                    handlers.AddRange(handler.GetInvocationList());
                }
            }
        }

        return [.. handlers];
    }

    /// <summary>
    /// 读取宿主类型上全部委托字段的处理器快照
    /// </summary>
    /// <remarks>
    /// 字段名随运行时版本变化，测试与产品一样按字段类型发现委托字段。
    /// </remarks>
    /// <param name="hostType">事件宿主类型</param>
    /// <returns>处理器数组</returns>
    private static Delegate[] ReadStaticEventHandlers(Type hostType)
    {
        var handlers = new List<Delegate>();
        foreach (var field in hostType.GetFields(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (!typeof(Delegate).IsAssignableFrom(field.FieldType))
            {
                continue;
            }

            var target = field.IsStatic ? null : AppDomain.CurrentDomain;
            if (field.GetValue(target) is Delegate value)
            {
                handlers.AddRange(value.GetInvocationList());
            }
        }

        return [.. handlers];
    }

    /// <summary>
    /// 从插件程序集创建指向插件代码的委托
    /// </summary>
    /// <remarks>
    /// 委托的方法声明类型落在可回收装载上下文里，供锚点的归属判定识别为插件引用。
    /// </remarks>
    /// <param name="assembly">插件程序集</param>
    /// <param name="methodName">PluginCallbacks 上的静态方法名</param>
    /// <param name="delegateType">委托类型</param>
    /// <returns>指向插件代码的委托</returns>
    private static Delegate CreatePluginCallback(Assembly assembly, string methodName, Type delegateType)
    {
        var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
        return Delegate.CreateDelegate(delegateType, callbacks.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!);
    }

    /// <summary>
    /// 构造收集告警日志的服务容器
    /// </summary>
    /// <remarks>
    /// 锚点经 <see cref="ILoggerFactory" /> 写告警，失败可在日志里观测且带插件标识。
    /// </remarks>
    /// <param name="logger">收到的日志记录器</param>
    /// <returns>服务容器</returns>
    private static ServiceProvider BuildLoggingServices(out ListLogger logger)
    {
        var listLogger = new ListLogger();
        logger = listLogger;
        return new ServiceCollection()
            .AddLogging(builder => builder.AddProvider(new ListLoggerProvider(listLogger)))
            .BuildServiceProvider();
    }

    /// <summary>
    /// 验证静态回调锚点摘掉插件订阅的进程级静态事件
    /// </summary>
    [Test]
    public async Task StaticCallbackAnchor_RemovesPluginHandlersFromProcessEvents()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var onProcessExit = (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), callbacks.GetMethod("OnProcessExit")!);
            var onUnobserved = (EventHandler<UnobservedTaskExceptionEventArgs>)Delegate.CreateDelegate(typeof(EventHandler<UnobservedTaskExceptionEventArgs>), callbacks.GetMethod("OnUnobservedTask")!);

            AppDomain.CurrentDomain.ProcessExit += onProcessExit;
            TaskScheduler.UnobservedTaskException += onUnobserved;
            await Assert.That(ReadStaticEventHandlers(typeof(AppDomain))).Contains(onProcessExit);
            await Assert.That(ReadStaticEventHandlers(typeof(TaskScheduler))).Contains(onUnobserved);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionStaticCallbackAnchor().Evict(new FurionCacheEvictionContext("static-callback-anchor", assembly, loader, services));

            await Assert.That(ReadStaticEventHandlers(typeof(AppDomain))).DoesNotContain(onProcessExit);
            await Assert.That(ReadStaticEventHandlers(typeof(TaskScheduler))).DoesNotContain(onUnobserved);
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证诊断监听器锚点摘掉 Meter 监听器上的插件回调
    /// </summary>
    [Test]
    public async Task DiagnosticsListenerAnchor_RemovesMeterListenerOwnedByPlugin()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var onPublished = (Action<MeterInstrumentBase, MeterListenerBase>)Delegate.CreateDelegate(
                typeof(Action<MeterInstrumentBase, MeterListenerBase>),
                callbacks.GetMethod("OnInstrumentPublished")!);
            callbacks.GetMethod("Reset")!.Invoke(null, null);

            using var meter = new Meter("furion-cache-anchor-probe");
            using var listener = new MeterListenerBase { InstrumentPublished = onPublished };
            listener.Start();
            _ = meter.CreateCounter<int>("furion.cache.probe");
            await Assert.That(ReadFixtureCount(callbacks)).IsGreaterThan(0);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionDiagnosticsListenerCacheAnchor().Evict(new FurionCacheEvictionContext("diagnostics-listener-anchor", assembly, loader, services));

            var afterEviction = ReadFixtureCount(callbacks);
            _ = meter.CreateCounter<int>("furion.cache.probe.later");
            await Assert.That(ReadFixtureCount(callbacks)).IsEqualTo(afterEviction);
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证诊断监听器锚点摘掉 Activity 监听器上的插件回调
    /// </summary>
    /// <remarks>
    /// 把插件的 <c>ShouldListenTo</c> 委托挂在监听器上作为归属证据。
    /// </remarks>
    [Test]
    public async Task DiagnosticsListenerAnchor_RemovesActivityListenerOwnedByPlugin()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var shouldListen = (Func<ActivitySource, bool>)Delegate.CreateDelegate(
                typeof(Func<ActivitySource, bool>),
                callbacks.GetMethod("ShouldListenTo")!);
            callbacks.GetMethod("Reset")!.Invoke(null, null);

            using var listener = new ActivityListener { ShouldListenTo = shouldListen };
            ActivitySource.AddActivityListener(listener);
            using (var beforeSource = new ActivitySource("furion-cache-anchor-probe-before", "1.0.0"))
            {
                using (beforeSource.StartActivity("before-eviction"))
                {
                }
            }

            await Assert.That(ReadFixtureCount(callbacks)).IsGreaterThan(0);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionDiagnosticsListenerCacheAnchor().Evict(new FurionCacheEvictionContext("activity-listener-anchor", assembly, loader, services));

            var afterEviction = ReadFixtureCount(callbacks);
            using (var afterSource = new ActivitySource("furion-cache-anchor-probe-after", "1.0.0"))
            {
                using (afterSource.StartActivity("after-eviction"))
                {
                }
            }

            await Assert.That(ReadFixtureCount(callbacks)).IsEqualTo(afterEviction);
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证事件监听器锚点摘除插件派生监听器并移除插件事件源
    /// </summary>
    [Test]
    public async Task EventListenerAnchor_RemovesPluginListenerAndEventSource()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var listenerType = assembly.GetType("Plugin.PinnedEventListener", throwOnError: true)!;
            var sourceType = assembly.GetType("Plugin.PinnedEventSource", throwOnError: true)!;
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;

            var listener = Activator.CreateInstance(listenerType)!;
            var source = (EventSource)Activator.CreateInstance(sourceType)!;
            callbacks.GetMethod("Reset")!.Invoke(null, null);
            await Assert.That(source).IsNotNull();
            sourceType.GetMethod("WriteTick")!.Invoke(source, null);
            await Assert.That(ReadFixtureCount(callbacks)).IsGreaterThan(0);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionEventListenerCacheAnchor().Evict(new FurionCacheEvictionContext("event-listener-anchor", assembly, loader, services));

            var afterEviction = ReadFixtureCount(callbacks);
            using var laterSource = (EventSource)Activator.CreateInstance(sourceType)!;
            sourceType.GetMethod("WriteTick")!.Invoke(laterSource, null);
            await Assert.That(ReadFixtureCount(callbacks)).IsEqualTo(afterEviction);
            GC.KeepAlive(listener);
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证诊断监听器锚点无锁时不改写静态表并登记失败
    /// </summary>
    /// <remarks>
    /// 夹具只有监听器集合字段，没有可解析的锁对象。
    /// 锁不可用时锚点不做移除，集合不变，上下文记录失败。
    /// </remarks>
    [Test]
    public async Task DiagnosticsListenerAnchor_WithoutLock_LeavesListenersUnchangedAndReportsFailure()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callback = CreatePluginCallback(assembly, "ShouldListenTo", typeof(Func<ActivitySource, bool>));
            var listener = new FixtureListener { Callback = callback };
            var list = LocklessListenerHost.Listeners;
            list.Add(listener);
            var snapshot = list.ToArray();

            using var services = BuildLoggingServices(out var logger);
            var context = new FurionCacheEvictionContext("diagnostics-lockless", assembly, loader, services);

            try
            {
                var removed = new FurionDiagnosticsListenerCacheAnchor().EvictHost(typeof(LocklessListenerHost), context);

                await Assert.That(removed).IsEqualTo(0);
                await Assert.That(LocklessListenerHost.Listeners).IsSameReferenceAs(list);
                await Assert.That(LocklessListenerHost.Listeners).IsEquivalentTo(snapshot, CollectionOrdering.Matching);
                await Assert.That(context.Failures.Any(static failure => failure.Contains("lock", StringComparison.OrdinalIgnoreCase))).IsTrue()
                    .Because("a missing lock object must be reported as an eviction failure");
                await Assert.That(context.Failures.Any(static failure => failure.Contains("left unchanged", StringComparison.Ordinal))).IsTrue();
                await Assert.That(logger.Messages.Any(static message => message.Contains("diagnostics-lockless", StringComparison.Ordinal) && message.Contains("lock", StringComparison.OrdinalIgnoreCase))).IsTrue()
                    .Because("the failure must be observable in a warning log that keeps the plugin id and the reason");
            }
            finally
            {
                list.Clear();
            }
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证诊断监听器锚点在集合不可移除时登记失败且不改写集合
    /// </summary>
    /// <remarks>
    /// 夹具提供锁对象，但监听器集合是只读集合，移除会抛 <see cref="NotSupportedException" />。
    /// 结构不匹配计入失败，集合不变，移除数为 0。
    /// </remarks>
    [Test]
    public async Task DiagnosticsListenerAnchor_UnsupportedRemovalKind_ReportsFailureAndLeavesListenersUnchanged()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callback = CreatePluginCallback(assembly, "ShouldListenTo", typeof(Func<ActivitySource, bool>));
            ReadOnlyListenerHost.Listeners = Array.AsReadOnly([new FixtureListener { Callback = callback }]);

            using var services = BuildLoggingServices(out var logger);
            var context = new FurionCacheEvictionContext("diagnostics-readonly", assembly, loader, services);

            try
            {
                var removed = new FurionDiagnosticsListenerCacheAnchor().EvictHost(typeof(ReadOnlyListenerHost), context);

                await Assert.That(removed).IsEqualTo(0);
                await Assert.That(ReadOnlyListenerHost.Listeners.Count).IsEqualTo(1);
                await Assert.That(context.Failures).IsNotEmpty()
                    .Because("a listener collection that cannot remove items must fail the eviction instead of only logging at debug level");
                await Assert.That(context.Failures.Any(static failure => failure.Contains("removing a listener", StringComparison.Ordinal))).IsTrue();
                await Assert.That(logger.Messages.Any(static message => message.Contains("diagnostics-readonly", StringComparison.Ordinal))).IsTrue();
            }
            finally
            {
                ReadOnlyListenerHost.Listeners = Array.AsReadOnly(Array.Empty<FixtureListener>());
            }
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证事件监听器锚点无锁时不释放监听器并登记失败
    /// </summary>
    /// <remarks>
    /// 夹具只有 <c>s_Listeners</c> 字段，没有锁访问器。
    /// 锁不可用时锚点保留链表头，不调用监听器 <c>Dispose</c>，插件监听器仍能收到后续事件。
    /// 上下文与警告日志都记录这次失败。
    /// </remarks>
    [Test]
    public async Task EventListenerAnchor_WithoutLock_LeavesListenersAndReportsFailure()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var listenerType = assembly.GetType("Plugin.PinnedEventListener", throwOnError: true)!;
            var sourceType = assembly.GetType("Plugin.PinnedEventSource", throwOnError: true)!;
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var listener = (EventListener)Activator.CreateInstance(listenerType)!;
            var source = (EventSource)Activator.CreateInstance(sourceType)!;

            try
            {
                callbacks.GetMethod("Reset")!.Invoke(null, null);
                sourceType.GetMethod("WriteTick")!.Invoke(source, null);
                await Assert.That(ReadFixtureCount(callbacks)).IsGreaterThan(0);

                LocklessEventListenerHost.s_Listeners = listener;
                using var services = BuildLoggingServices(out var logger);
                var context = new FurionCacheEvictionContext("event-lockless", assembly, loader, services);

                var removed = new FurionEventListenerCacheAnchor().EvictHost(typeof(LocklessEventListenerHost), context);

                await Assert.That(removed).IsEqualTo(0);
                await Assert.That(LocklessEventListenerHost.s_Listeners).IsSameReferenceAs(listener);
                await Assert.That(context.Failures.Any(static failure => failure.Contains("lock", StringComparison.OrdinalIgnoreCase))).IsTrue()
                    .Because("a missing lock object must be reported as an eviction failure");
                await Assert.That(logger.Messages.Any(static message => message.Contains("event-lockless", StringComparison.Ordinal) && message.Contains("lock", StringComparison.OrdinalIgnoreCase))).IsTrue()
                    .Because("the failure must be observable in a warning log that keeps the plugin id and the reason");

                var beforeLater = ReadFixtureCount(callbacks);
                sourceType.GetMethod("WriteTick")!.Invoke(source, null);
                await Assert.That(ReadFixtureCount(callbacks)).IsGreaterThan(beforeLater)
                    .Because("the plugin listener must stay subscribed when the runtime lock cannot be resolved");
            }
            finally
            {
                LocklessEventListenerHost.s_Listeners = null;
                listener.Dispose();
                source.Dispose();
            }
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证链表字段形状不对时登记缺失目标且不释放监听器
    /// </summary>
    /// <remarks>
    /// 夹具提供锁对象，但 <c>s_Listeners</c> 字段声明为 <c>object</c>，找不到 <c>m_Next</c> 后继字段。
    /// 结构不匹配登记缺失目标，不释放监听器。
    /// </remarks>
    [Test]
    public async Task EventListenerAnchor_MismatchedLinkedListShape_ReportsMissingTargetAndDoesNotDispose()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var listenerType = assembly.GetType("Plugin.PinnedEventListener", throwOnError: true)!;
            var sourceType = assembly.GetType("Plugin.PinnedEventSource", throwOnError: true)!;
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var listener = (EventListener)Activator.CreateInstance(listenerType)!;
            var source = (EventSource)Activator.CreateInstance(sourceType)!;

            try
            {
                callbacks.GetMethod("Reset")!.Invoke(null, null);
                sourceType.GetMethod("WriteTick")!.Invoke(source, null);
                await Assert.That(ReadFixtureCount(callbacks)).IsGreaterThan(0);

                MismatchedEventListenerHost.s_Listeners = listener;
                using var services = BuildLoggingServices(out _);
                var context = new FurionCacheEvictionContext("event-mismatch", assembly, loader, services);

                var removed = new FurionEventListenerCacheAnchor().EvictHost(typeof(MismatchedEventListenerHost), context);

                await Assert.That(removed).IsEqualTo(0);
                await Assert.That(MismatchedEventListenerHost.s_Listeners).IsSameReferenceAs(listener);
                await Assert.That(context.MissingTargets.Any(static target => target.EndsWith("." + "m_Next", StringComparison.Ordinal))).IsTrue()
                    .Because("a missing linked-list field must be reported as a missing eviction target");
                await Assert.That(context.MissingTargets).Contains("System.Diagnostics.Tracing.EventListener.s_EventSources");

                var beforeWrite = ReadFixtureCount(callbacks);
                sourceType.GetMethod("WriteTick")!.Invoke(source, null);
                await Assert.That(ReadFixtureCount(callbacks)).IsGreaterThan(beforeWrite)
                    .Because("the listener must not be disposed when the linked-list structure cannot be walked");
            }
            finally
            {
                MismatchedEventListenerHost.s_Listeners = null;
                listener.Dispose();
                source.Dispose();
            }
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证 Json.NET 静态缓存的普通字典剔除归属插件条目
    /// </summary>
    /// <remarks>
    /// 部分静态缓存是普通字典，只按并发字典剔除会漏清。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task JsonNetAnchor_EvictsOwnedEntriesFromOrdinaryDictionary(CancellationToken cancellationToken)
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            JsonNetCacheHost.Table.Clear();
            JsonNetCacheHost.Table[pluginType] = 1;
            JsonNetCacheHost.Table[typeof(object)] = 2;

            var method = typeof(FurionJsonNetCacheAnchor).GetMethod("EvictStaticCaches", BindingFlags.Static | BindingFlags.NonPublic);
            await Assert.That(method).IsNotNull();
            var removed = (int)method!.Invoke(null, [typeof(JsonNetCacheHost), loader])!;

            await Assert.That(removed).IsEqualTo(1);
            await Assert.That(JsonNetCacheHost.Table.ContainsKey(pluginType)).IsFalse();
            await Assert.That(JsonNetCacheHost.Table.ContainsKey(typeof(object))).IsTrue();
        }
        finally
        {
            JsonNetCacheHost.Table.Clear();
            loader.Unload();
        }
    }

    /// <summary>
    /// 暴露普通字典的 Json.NET 缓存宿主假实现
    /// </summary>
    private sealed class JsonNetCacheHost
    {
        /// <summary>
        /// 普通字典缓存表
        /// </summary>
        public static readonly Dictionary<object, object?> Table = [];
    }

    /// <summary>
    /// 验证静态回调锚点摘掉插件订阅的控制台取消键事件
    /// </summary>
    [Test]
    public async Task StaticCallbackAnchor_RemovesPluginHandlersFromConsoleCancelKeyPress()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var onCancel = (ConsoleCancelEventHandler)Delegate.CreateDelegate(typeof(ConsoleCancelEventHandler), callbacks.GetMethod("OnCancelKeyPress")!);

            Console.CancelKeyPress += onCancel;
            await Assert.That(ReadConsoleCancelHandlers()).Contains(onCancel);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionStaticCallbackAnchor().Evict(new FurionCacheEvictionContext("console-callback-anchor", assembly, loader, services));

            await Assert.That(ReadConsoleCancelHandlers()).DoesNotContain(onCancel);
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证静态回调锚点识别并摘除捕获插件对象的主机闭包处理器
    /// </summary>
    [Test]
    public async Task StaticCallbackAnchor_RemovesHandlerWhoseClosureCapturesPluginObject()
    {
        var loader = new CollectiblePluginContext();
        ConsoleCancelEventHandler? handler = null;
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var pluginInstance = Activator.CreateInstance(pluginType)!;
            handler = (_, _) => GC.KeepAlive(pluginInstance);

            Console.CancelKeyPress += handler;
            await Assert.That(ReadConsoleCancelHandlers()).Contains(handler);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionStaticCallbackAnchor().Evict(new FurionCacheEvictionContext("closure-callback-anchor", assembly, loader, services));

            await Assert.That(ReadConsoleCancelHandlers()).DoesNotContain(handler)
                .Because("a host closure that captures a plugin object still pins the plugin load context");
        }
        finally
        {
            if (handler is not null)
            {
                Console.CancelKeyPress -= handler;
            }

            loader.Unload();
        }
    }

    /// <summary>
    /// 验证静态回调锚点摘掉默认上下文事件与网络变更事件的插件处理器
    /// </summary>
    [Test]
    public async Task StaticCallbackAnchor_RemovesPluginHandlersFromDefaultContextAndNetworkChangeEvents()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var onResolving = (Func<AssemblyLoadContext, AssemblyName, Assembly?>)Delegate.CreateDelegate(
                typeof(Func<AssemblyLoadContext, AssemblyName, Assembly?>),
                callbacks.GetMethod("OnResolving")!);
            var onNetwork = (NetworkAddressChangedEventHandler)Delegate.CreateDelegate(
                typeof(NetworkAddressChangedEventHandler),
                callbacks.GetMethod("OnNetworkAddressChanged")!);
            var onRefreshed = (RefreshEventHandler)Delegate.CreateDelegate(
                typeof(RefreshEventHandler),
                callbacks.GetMethod("OnRefreshed")!);

            AssemblyLoadContext.Default.Resolving += onResolving;
            NetworkChange.NetworkAddressChanged += onNetwork;
            TypeDescriptor.Refreshed += onRefreshed;
            await Assert.That(ReadDefaultContextResolvingHandlers()).Contains(onResolving);
            await Assert.That(ReadNetworkChangeHandlers()).Contains(onNetwork);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionStaticCallbackAnchor().Evict(new FurionCacheEvictionContext("process-callback-anchor", assembly, loader, services));

            await Assert.That(ReadDefaultContextResolvingHandlers()).DoesNotContain(onResolving);
            await Assert.That(ReadNetworkChangeHandlers()).DoesNotContain(onNetwork);
            await Assert.That(ReadRefreshedHandlers()).DoesNotContain(onRefreshed);
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 读取类型描述符刷新事件的处理器快照
    /// </summary>
    /// <returns>处理器数组</returns>
    private static Delegate[] ReadRefreshedHandlers()
    {
        var field = typeof(TypeDescriptor).GetField("Refreshed", BindingFlags.Static | BindingFlags.NonPublic);
        return field?.GetValue(null) is Delegate value ? value.GetInvocationList() : [];
    }

    /// <summary>
    /// 验证通用清扫锚点只清配置点名的第三方缓存插件条目
    /// </summary>
    /// <remarks>
    /// 配置项 <see cref="FurionCacheEvictionOptions.StaticSweepTargets" /> 写成 .NET 类型名。
    /// 未配置或点名为空时锚点不扫描任何类型。
    /// </remarks>
    [Test]
    public async Task StaticSweepAnchor_RemovesPluginEntriesOnlyForConfiguredTargets()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var hostType = typeof(FurionCacheAnchorTests).Assembly.GetType(StaticSweepProbeTypeName, throwOnError: true)!;
            var cache = hostType.GetField("Entries", BindingFlags.Static | BindingFlags.Public)!.GetValue(null)!;
            var entries = (IDictionary)cache;
            entries[pluginType] = "plugin";
            entries[typeof(FurionCacheAnchorTests)] = "host";

            using var services = BuildSweepServices($"{StaticSweepProbeTypeName}, {typeof(FurionCacheAnchorTests).Assembly.GetName().Name}");
            new FurionStaticCacheSweepAnchor().Evict(new FurionCacheEvictionContext("static-sweep", assembly, loader, services));

            await Assert.That(entries.Keys.Cast<object>()).DoesNotContain(pluginType);
            await Assert.That(entries.Keys.Cast<object>()).Contains(typeof(FurionCacheAnchorTests));

            using var bare = BuildSweepServices(StaticSweepProbeTypeName);
            entries[pluginType] = "plugin-again";
            new FurionStaticCacheSweepAnchor().Evict(new FurionCacheEvictionContext("static-sweep-bare", assembly, loader, bare));
            await Assert.That(entries.Keys.Cast<object>()).DoesNotContain(pluginType);

            using var invalid = BuildSweepServices("Furion.Tests.DoesNotExist, Furion.Tests");
            new FurionStaticCacheSweepAnchor().Evict(new FurionCacheEvictionContext("static-sweep-invalid", assembly, loader, invalid));

            using var empty = new ServiceCollection().BuildServiceProvider();
            new FurionStaticCacheSweepAnchor().Evict(new FurionCacheEvictionContext("static-sweep", assembly, loader, empty));
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证按程序集键判定归属
    /// </summary>
    [Test]
    public async Task KeyReferencesContext_AssemblyOwnedByContext()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);

            await Assert.That(FurionCacheReflection.KeyReferencesContext(assembly, loader)).IsTrue();
            await Assert.That(FurionCacheReflection.KeyReferencesContext(typeof(FurionCacheAnchorTests).Assembly, loader)).IsFalse();
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证缓存键继承字段里的插件类型命中归属
    /// </summary>
    [Test]
    public async Task KeyReferencesContext_DerivedKeyInheritedField()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var key = new DerivedCacheKey { Held = pluginType };

            await Assert.That(FurionCacheReflection.KeyReferencesContext(key, loader)).IsTrue()
                .Because("a cache key inheriting the field that references the plugin type must be detected.");
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 带插件类型字段的缓存键基类
    /// </summary>
    private class CacheKeyBase
    {
        /// <summary>
        /// 持有的插件类型
        /// </summary>
        public Type? Held { get; init; }
    }

    /// <summary>
    /// 继承字段的缓存键
    /// </summary>
    private sealed class DerivedCacheKey : CacheKeyBase
    {
        /// <summary>
        /// 缓存键名称
        /// </summary>
        public string Name { get; init; } = string.Empty;
    }

    /// <summary>
    /// 验证 Json.NET 锚点清掉默认序列化器里的插件契约
    /// </summary>
    [Test]
    public async Task JsonNetAnchor_RemovesDefaultSettingsResolverContractOwnedByPlugin()
    {
        var loader = new CollectiblePluginContext();
        var resolver = new Newtonsoft.Json.Serialization.DefaultContractResolver();
        try
        {
            Newtonsoft.Json.JsonConvert.DefaultSettings = () => new Newtonsoft.Json.JsonSerializerSettings { ContractResolver = resolver };
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            _ = Newtonsoft.Json.JsonConvert.SerializeObject(Activator.CreateInstance(pluginType));
            pluginType = null!;

            await Assert.That(ReferencesLoadContext(resolver, loader)).IsTrue().Because("the default serializer resolver must hold the plugin contract before eviction");

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionJsonNetCacheAnchor().Evict(new FurionCacheEvictionContext("jsonnet-default-settings", assembly, loader, services));

            await Assert.That(ReferencesLoadContext(resolver, loader)).IsFalse().Because("the default serializer resolver must not hold the plugin contract after eviction");
        }
        finally
        {
            Newtonsoft.Json.JsonConvert.DefaultSettings = null;
            resolver = null!;
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证 Json.NET 锚点清除插件持有的默认设置委托
    /// </summary>
    [Test]
    public async Task JsonNetAnchor_ClearsPluginOwnedDefaultSettingsFactory()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var pluginInstance = Activator.CreateInstance(pluginType)!;
            Newtonsoft.Json.JsonConvert.DefaultSettings = () =>
            {
                GC.KeepAlive(pluginInstance);
                return new Newtonsoft.Json.JsonSerializerSettings();
            };

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionJsonNetCacheAnchor().Evict(new FurionCacheEvictionContext("jsonnet-default-settings-owner", assembly, loader, services));

            await Assert.That(Newtonsoft.Json.JsonConvert.DefaultSettings is null).IsTrue()
                .Because("the default settings delegate belongs to the removed plugin and must not stay subscribed");
        }
        finally
        {
            Newtonsoft.Json.JsonConvert.DefaultSettings = null;
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证容器剔除按程序集键移除条目并保留宿主条目
    /// </summary>
    [Test]
    public async Task EvictOwnedEntries_RemovesOwnedAssemblyFromDictionary()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var hostAssembly = typeof(FurionCacheAnchorTests).Assembly;
            var container = new Dictionary<object, object?>
            {
                [assembly] = "plugin",
                [hostAssembly] = "host"
            };

            await Assert.That(FurionCacheReflection.EvictOwnedEntries(container, loader)).IsEqualTo(1);
            await Assert.That(container).DoesNotContainKey(assembly);
            await Assert.That(container).ContainsKey(hostAssembly);
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证 Json.NET 锚点移除插件类型的创建器缓存条目
    /// </summary>
    [Test]
    public async Task JsonNetAnchor_RemovesCreatorCacheEntryOwnedByPlugin()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;

            _ = Newtonsoft.Json.JsonConvert.DeserializeObject("{}", pluginType);
            var creatorCache = await ReadJsonNetStore("CreatorCache");
            creatorCache[pluginType] = null;
            await Assert.That(creatorCache.Keys.Cast<object>().ToArray()).Contains(key => FurionCacheReflection.KeyReferencesContext(key, loader));

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionJsonNetCacheAnchor().Evict(new FurionCacheEvictionContext("jsonnet-anchor", assembly, loader, services));

            await Assert.That(creatorCache.Keys.Cast<object>().ToArray()).DoesNotContain(key => FurionCacheReflection.KeyReferencesContext(key, loader));
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 读取 Json.NET 反射缓存的并发字典
    /// </summary>
    /// <param name="fieldName">静态字段名或嵌套缓存类型名</param>
    /// <returns>缓存字典</returns>
    private static async Task<IDictionary> ReadJsonNetStore(string fieldName)
    {
        var hostType = typeof(Newtonsoft.Json.JsonConvert).Assembly.GetType("Newtonsoft.Json.Serialization.JsonTypeReflector", throwOnError: true)!;
        var nestedType = hostType.GetNestedType(fieldName, BindingFlags.Public | BindingFlags.NonPublic);
        var store = nestedType is not null
            ? nestedType.GetField("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null)
            : hostType.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
        await Assert.That(store).IsNotNull();
        var concurrent = store!.GetType().GetField("_concurrentStore", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(store);
        return (await Assert.That(concurrent).IsAssignableTo<IDictionary>())!;
    }

    /// <summary>
    /// 验证构造函数缓存锚点移除插件类型时不抛异常
    /// </summary>
    [Test]
    public async Task ActivatorUtilitiesAnchor_RemovesPluginTypeWithoutAmbiguousMatch()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            using var services = new ServiceCollection().BuildServiceProvider();
            _ = ActivatorUtilities.CreateFactory(pluginType, Type.EmptyTypes);

            var context = new FurionCacheEvictionContext("activator-anchor", assembly, loader, services);
            Exception? exception = null;
            try
            {
                new FurionActivatorUtilitiesCacheAnchor().Evict(context);
            }
            catch (Exception e)
            {
                exception = e;
            }

            await Assert.That(exception).IsNull();
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证插件标识为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Context_EmptyPluginId_Throws()
    {
        var (assembly, loadContext, services) = DefaultParts();

        await Assert.That(() => new FurionCacheEvictionContext(" ", assembly, loadContext, services)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证程序集为空时抛出参数空异常
    /// </summary>
    [Test]
    public async Task Context_NullAssembly_Throws()
    {
        var (_, loadContext, services) = DefaultParts();

        await Assert.That(() => new FurionCacheEvictionContext("p", null!, loadContext, services)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证装载上下文为空时抛出参数空异常
    /// </summary>
    [Test]
    public async Task Context_NullLoadContext_Throws()
    {
        var (assembly, _, services) = DefaultParts();

        await Assert.That(() => new FurionCacheEvictionContext("p", assembly, null!, services)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证服务提供器为空时抛出参数空异常
    /// </summary>
    [Test]
    public async Task Context_NullServices_Throws()
    {
        var (assembly, loadContext, _) = DefaultParts();

        await Assert.That(() => new FurionCacheEvictionContext("p", assembly, loadContext, null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证释放器入参为空时抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Releaser_NullArguments_Throw(CancellationToken cancellationToken)
    {
        var (assembly, _, services) = DefaultParts();
        var logger = NullLogger.Instance;

        var timeProvider = TimeProvider.System;
        var timeout = TimeSpan.FromSeconds(5);

        await Assert.That(() => FurionCacheAnchorReleaser.EvictAllAsync(null!, assembly, "p", logger, timeProvider, timeout, new FurionCacheEvictionOptions(), cancellationToken)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => FurionCacheAnchorReleaser.EvictAllAsync(services, null!, "p", logger, timeProvider, timeout, new FurionCacheEvictionOptions(), cancellationToken)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, " ", logger, timeProvider, timeout, new FurionCacheEvictionOptions(), cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "p", null!, timeProvider, timeout, new FurionCacheEvictionOptions(), cancellationToken)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "p", logger, null!, timeout, new FurionCacheEvictionOptions(), cancellationToken)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证缺少 MVC 服务时锚点调用不抛异常
    /// </summary>
    [Test]
    public async Task MvcAnchor_WithoutMvcServices_DoesNotThrow()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("mvc-anchor", assembly, loader, services);

            Exception? exception = null;
            try
            {
                new FurionMvcCacheAnchor().Evict(context);
            }
            catch (Exception e)
            {
                exception = e;
            }

            await Assert.That(exception).IsNull();
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证模型绑定器缓存清理与弱键字段缓存
    /// </summary>
    [Test]
    public async Task MvcAnchor_ClearsBinderDictionary_AndCachesFields()
    {
        var binder = new FakeBinderFactory();
        binder.Table.TryAdd(1, 1);
        binder.Table.TryAdd(2, 2);
        var services = new ServiceCollection().AddSingleton<IModelBinderFactory>(binder).BuildServiceProvider();

        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var context = new FurionCacheEvictionContext("mvc-anchor", assembly, loader, services);

            new FurionMvcCacheAnchor().Evict(context);
            await Assert.That(binder.Table).IsEmpty();

            binder.Table.TryAdd(3, 3);
            new FurionMvcCacheAnchor().Evict(context);
            await Assert.That(binder.Table).IsEmpty();

            var cacheField = typeof(FurionMvcCacheAnchor).GetField("s_instanceDictionaryFields", BindingFlags.NonPublic | BindingFlags.Static);
            var cache = (await Assert.That(cacheField!.GetValue(null)).IsTypeOf<ConditionalWeakTable<Type, FieldInfo[]>>())!;
            await Assert.That(cache.TryGetValue(typeof(FakeBinderFactory), out var cachedFields)).IsTrue();
            await Assert.That(cachedFields).IsNotNull();
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证动态发射缓存剔除插件类型且上下文可回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task JsonAnchor_RemovesReflectionEmitEntries_AndCollectsContext(CancellationToken cancellationToken)
    {
        var weakContext = await LoadSerializeEvictAndUnloadAsync();

        await AssertContextCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 验证 JSON 缓存锚点保留共享选项实例且只清插件槽
    /// </summary>
    [Test]
    public async Task JsonAnchor_SharedOptions_KeepInstance_AndClearOwnedSlots()
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var dtoType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var instance = Activator.CreateInstance(dtoType)!;
            for (var index = 0; index < 4; index++)
            {
                JsonSerializer.Serialize(instance);
                JsonSerializer.Serialize(instance, JsonSerializerOptions.Web);
                JsonSerializer.Serialize(instance, JsonSerializerOptions.Strict);
            }

            var before = SnapshotSharedJsonRootSlots();
            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionJsonCacheAnchor().Evict(new FurionCacheEvictionContext("json-shared", assembly, loader, services));
            var after = SnapshotSharedJsonRootSlots();

            await Assert.That(JsonSerializerOptions.Default).IsSameReferenceAs(before.Default);
            await Assert.That(JsonSerializerOptions.Web).IsSameReferenceAs(before.Web);
            await Assert.That(JsonSerializerOptions.Strict).IsSameReferenceAs(before.Strict);
            for (var index = 0; index < before.Slots.Length; index++)
            {
                var beforeSlot = before.Slots[index];
                var owned = beforeSlot is JsonTypeInfo metadata
                            && ReferenceEquals(AssemblyLoadContext.GetLoadContext(metadata.Type.Assembly), loader);
                if (owned)
                {
                    await Assert.That(after.Slots[index]).IsNull()
                        .Because("a plugin-owned root cache slot of a shared options instance must be cleared");
                }
                else
                {
                    await Assert.That(after.Slots[index]).IsSameReferenceAs(beforeSlot)
                        .Because("a root cache slot that does not reference the plugin must be kept");
                }
            }
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 快照共享 JSON 选项实例与私有根缓存槽
    /// </summary>
    /// <returns>三个共享实例与按实例排列的槽值</returns>
    private static (JsonSerializerOptions Default, JsonSerializerOptions Web, JsonSerializerOptions Strict, object?[] Slots) SnapshotSharedJsonRootSlots()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var optionsInstances = new[] { JsonSerializerOptions.Default, JsonSerializerOptions.Web, JsonSerializerOptions.Strict };
        var slots = new List<object?>();
        foreach (var options in optionsInstances)
        {
            foreach (var fieldName in new[] { "_lastTypeInfo", "_objectTypeInfo" })
            {
                slots.Add(typeof(JsonSerializerOptions).GetField(fieldName, flags)?.GetValue(options));
            }
        }

        return (optionsInstances[0], optionsInstances[1], optionsInstances[2], [.. slots]);
    }

    /// <summary>
    /// 验证平台静态选项缓存的插件类型被清理且上下文回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task JsonAnchor_ClearsPlatformOptions_AndCollectsContext(CancellationToken cancellationToken)
    {
        var weakContext = await LoadSerializeWithPlatformOptionsEvictAndUnloadAsync();

        await AssertContextCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 验证释放器调用全部锚点且归属判定只认插件装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Releaser_InvokesAnchors_AndOwnsPluginTypeOnly(CancellationToken cancellationToken)
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var anchor = new RecordingAnchor(pluginType);
            using var services = new ServiceCollection().AddSingleton<IFurionCacheAnchor>(anchor).BuildServiceProvider();

            await FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "rel-anchor", NullLogger.Instance, TimeProvider.System, TimeSpan.FromSeconds(5), new FurionCacheEvictionOptions(), cancellationToken);

            await Assert.That(anchor.Called).IsTrue();
            await Assert.That(anchor.PluginId).IsEqualTo("rel-anchor");
            await Assert.That(anchor.OwnsPluginType).IsTrue();
            await Assert.That(anchor.OwnsHostType).IsFalse();
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证预算中途耗尽时把未执行的锚点计为失败
    /// </summary>
    /// <remarks>
    /// 跳过只计已判定禁用的锚点。
    /// 未执行从当前下标到末尾全部计失败，三种结局之和必须等于锚点总数。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BudgetExhausted_CountsUnrunAnchorsAsFailed(CancellationToken cancellationToken)
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var clock = new ManualTimeProvider();
            var logger = new ListLogger();
            using var services = new ServiceCollection()
                .AddSingleton<IFurionCacheAnchor>(new FurionMetricsCacheAnchor())
                .AddSingleton<IFurionCacheAnchor>(new RecordingAnchor(pluginType))
                .AddSingleton<IFurionCacheAnchor>(new AdvancingAnchor(clock))
                .AddSingleton<IFurionCacheAnchor>(new RecordingAnchor(pluginType))
                .BuildServiceProvider();
            var options = new FurionCacheEvictionOptions { DisabledRules = [FurionCacheEvictionRules.Metrics] };

            var result = await FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "rel-budget", logger, clock, TimeSpan.FromSeconds(5), options, cancellationToken);

            await Assert.That(result.SkippedAnchors).IsEqualTo(1);
            await Assert.That(result.SucceededAnchors).IsEqualTo(2);
            await Assert.That(result.FailedAnchors).IsEqualTo(1)
                .Because("The anchor that never ran after the budget ran out must be counted as failed, without subtracting the already-skipped anchors again.");
            await Assert.That(result.SucceededAnchors + result.FailedAnchors + result.SkippedAnchors).IsEqualTo(4)
                .Because("Every anchor must land in exactly one of succeeded, failed and skipped.");
            await Assert.That(logger.Messages).Contains(static message => message.Contains("before 1 anchor(s)", StringComparison.Ordinal));
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证单个锚点抛异常不阻断其余锚点执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Releaser_ThrowingAnchor_DoesNotStopOthers(CancellationToken cancellationToken)
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var following = new RecordingAnchor(pluginType);
            using var services = new ServiceCollection()
                .AddSingleton<IFurionCacheAnchor>(new ThrowingAnchor())
                .AddSingleton<IFurionCacheAnchor>(following)
                .BuildServiceProvider();

            var exception = await FurionExceptionCapture.CaptureAsync(() => FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "rel-anchor", NullLogger.Instance, TimeProvider.System, TimeSpan.FromSeconds(5), new FurionCacheEvictionOptions(), cancellationToken));

            await Assert.That(exception).IsNull();
            await Assert.That(following.Called).IsTrue();
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证锚点失败计入释放结局而不是只进日志
    /// </summary>
    /// <remarks>
    /// 失败数大于零表示缓存可能仍钉住插件类型。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Releaser_ThrowingAnchor_ReportsFailureAndContinues(CancellationToken cancellationToken)
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var following = new RecordingAnchor(pluginType);
            using var services = new ServiceCollection()
                .AddSingleton<IFurionCacheAnchor>(new ThrowingAnchor())
                .AddSingleton<IFurionCacheAnchor>(following)
                .BuildServiceProvider();

            var result = await FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "rel-anchor", NullLogger.Instance, TimeProvider.System, TimeSpan.FromSeconds(5), new FurionCacheEvictionOptions(), cancellationToken);

            await Assert.That(result.HasFailures).IsTrue();
            await Assert.That(result.FailedAnchors).IsEqualTo(1);
            await Assert.That(result.SucceededAnchors).IsEqualTo(1);
            await Assert.That(following.Called).IsTrue();
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证单个锚点挂死被限时放弃，不阻断其余锚点执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Releaser_HangingAnchor_IsBoundedAndContinues(CancellationToken cancellationToken)
    {
        var loader = new CollectiblePluginContext();
        HangingAnchor? hanging = null;
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            hanging = new HangingAnchor(pluginType);
            var following = new RecordingAnchor(pluginType);
            using var services = new ServiceCollection()
                .AddSingleton<IFurionCacheAnchor>(hanging)
                .AddSingleton<IFurionCacheAnchor>(following)
                .BuildServiceProvider();

            var result = await FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "rel-anchor", NullLogger.Instance, TimeProvider.System, TimeSpan.FromMilliseconds(120), new FurionCacheEvictionOptions(), cancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            await Assert.That(following.Called).IsTrue();
            await Assert.That(result.HasIncomplete).IsTrue();
        }
        finally
        {
            hanging?.Release();
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证缺失目标记录可累积且空目标抛参数异常
    /// </summary>
    [Test]
    public async Task Context_ReportMissingTarget_AccumulatesAndValidates()
    {
        var (assembly, loadContext, services) = DefaultParts();
        var context = new FurionCacheEvictionContext("p", assembly, loadContext, services);

        await Assert.That(context.MissingTargets).IsEmpty();
        await Assert.That(() => context.ReportMissingTarget(" ")).ThrowsExactly<ArgumentException>();

        context.ReportMissingTarget("Test.A");
        context.ReportMissingTarget("Test.B");

        await Assert.That(context.MissingTargets).IsEquivalentTo(["Test.A", "Test.B"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证锚点报告的必需目标缺失计入释放失败数且不阻断其余锚点
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Releaser_MissingTargetAnchor_ReportsFailureAndContinues(CancellationToken cancellationToken)
    {
        var loader = new CollectiblePluginContext();
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var following = new RecordingAnchor(pluginType);
            var logger = new ListLogger();
            using var services = new ServiceCollection()
                .AddSingleton<IFurionCacheAnchor>(new MissingTargetAnchor())
                .AddSingleton<IFurionCacheAnchor>(following)
                .BuildServiceProvider();

            var result = await FurionCacheAnchorReleaser.EvictAllAsync(services, assembly, "rel-anchor", logger, TimeProvider.System, TimeSpan.FromSeconds(5), new FurionCacheEvictionOptions(), cancellationToken);

            await Assert.That(result.HasFailures).IsTrue();
            await Assert.That(result.FailedAnchors).IsEqualTo(1);
            await Assert.That(result.SucceededAnchors).IsEqualTo(1);
            await Assert.That(following.Called).IsTrue();
            await Assert.That(logger.Messages).Contains(static message => message.Contains("Test.Missing.Target", StringComparison.Ordinal));
        }
        finally
        {
            loader.Unload();
        }
    }

    /// <summary>
    /// 验证锚点依赖的框架类型全名在当前 TFM 可解析
    /// </summary>
    /// <remarks>
    /// 任一目标改名或迁移后必须仍可解析，否则剔除会静默失效并破坏零残留。
    /// </remarks>
    [Test]
    public async Task AnchorTargets_AllResolveOnCurrentTfm()
    {
        var unresolved = FurionCacheAnchorTargets.All
            .Where(static name => ResolveFrameworkTarget(name) is null)
            .ToArray();

        await Assert.That(unresolved).IsEmpty();
    }

    /// <summary>
    /// 解析框架内部类型，先查已加载程序集再查平台程序集
    /// </summary>
    /// <param name="fullName">类型全名</param>
    /// <returns>类型，未找到返回为空</returns>
    private static Type? ResolveFrameworkTarget(string fullName)
    {
        if (FurionCacheReflection.FindTypeByName(fullName) is { } fromLoaded)
        {
            return fromLoaded;
        }

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string platformAssemblies)
        {
            return null;
        }

        foreach (var path in platformAssemblies.Split(Path.PathSeparator))
        {
            Assembly assembly;
            try
            {
                assembly = Assembly.Load(new AssemblyName(Path.GetFileNameWithoutExtension(path)));
            }
            catch (Exception)
            {
                continue;
            }

            try
            {
                if (assembly.GetType(fullName, throwOnError: false) is { } target)
                {
                    return target;
                }
            }
            catch (Exception)
            {
                continue;
            }
        }

        return null;
    }

    /// <summary>
    /// 在可回收上下文触发数据注解缓存并返回弱引用
    /// </summary>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> LoadDataAnnotationsEvictAndUnloadAsync()
    {
        var loader = new CollectiblePluginContext();
        var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
        var dtoType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        var instance = Activator.CreateInstance(dtoType)!;
        dtoType.GetProperty("Name")!.SetValue(instance, "furion");
        _ = Validator.TryValidateObject(instance, new ValidationContext(instance), null, validateAllProperties: true);

        using var services = new ServiceCollection().BuildServiceProvider();
        new FurionDataAnnotationsCacheAnchor().Evict(new FurionCacheEvictionContext("data-annotations-anchor", assembly, loader, services));

        var weakContext = new WeakReference(loader);
        loader.Unload();
        await Task.Yield();
        return weakContext;
    }

    /// <summary>
    /// 在可回收上下文触发类型描述符缓存并返回弱引用
    /// </summary>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> LoadTypeDescriptorEvictAndUnloadAsync()
    {
        var loader = new CollectiblePluginContext();
        var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
        var dtoType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        _ = TypeDescriptor.GetProperties(dtoType);

        using var services = new ServiceCollection().BuildServiceProvider();
        new FurionMvcCacheAnchor().Evict(new FurionCacheEvictionContext("mvc-anchor-typedescriptor", assembly, loader, services));

        var weakContext = new WeakReference(loader);
        loader.Unload();
        await Task.Yield();
        return weakContext;
    }

    /// <summary>
    /// 在可回收上下文触发 EF 服务提供者缓存并返回弱引用
    /// </summary>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> LoadEfEvictAndUnloadAsync()
    {
        var loader = new CollectiblePluginContext();
        var contextType = await LoadEfAnchorPluginContext(loader);

        using var services = new ServiceCollection().BuildServiceProvider();
        new FurionEntityFrameworkCacheAnchor().Evict(new FurionCacheEvictionContext("ef-anchor", contextType.Assembly, loader, services));

        var weakContext = new WeakReference(loader);
        loader.Unload();
        await Task.Yield();
        return weakContext;
    }

    /// <summary>
    /// 构造默认装载上下文的测试部件
    /// </summary>
    /// <returns>测试程序集、默认装载上下文与空服务提供器</returns>
    private static (Assembly Assembly, AssemblyLoadContext LoadContext, ServiceProvider Services) DefaultParts()
    {
        var assembly = typeof(FurionCacheAnchorTests).Assembly;
        var loadContext = AssemblyLoadContext.GetLoadContext(assembly)!;
        var services = new ServiceCollection().BuildServiceProvider();
        return (assembly, loadContext, services);
    }

    /// <summary>
    /// 在可回收上下文序列化插件类型并返回弱引用
    /// </summary>
    /// <remarks>
    /// 禁止内联，方法内不保留局部强引用。
    /// </remarks>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> LoadSerializeEvictAndUnloadAsync()
    {
        var loader = new CollectiblePluginContext();
        var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
        var dtoType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        var instance = Activator.CreateInstance(dtoType)!;

        for (var index = 0; index < 8; index++)
        {
            JsonSerializer.Serialize(instance, FurionJsonSerializer.PlatformOptions);
        }

        await Assert.That(CountReflectionEmitKeysOwnedBy(loader) > 0).IsTrue();

        using var services = new ServiceCollection().BuildServiceProvider();
        var context = new FurionCacheEvictionContext("json-anchor", assembly, loader, services);
        new FurionJsonCacheAnchor().Evict(context);

        await Assert.That(CountReflectionEmitKeysOwnedBy(loader)).IsEqualTo(0);

        var weakContext = new WeakReference(loader);
        loader.Unload();
        await Task.Yield();
        return weakContext;
    }

    /// <summary>
    /// 在可回收上下文用平台静态选项序列化并返回弱引用
    /// </summary>
    /// <remarks>
    /// 禁止内联，方法内不保留局部强引用。
    /// </remarks>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> LoadSerializeWithPlatformOptionsEvictAndUnloadAsync()
    {
        var loader = new CollectiblePluginContext();
        var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
        var dtoType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        var instance = Activator.CreateInstance(dtoType)!;

        for (var index = 0; index < 8; index++)
        {
            JsonSerializer.Serialize(instance, FurionJsonSerializer.PlatformOptions);
        }

        using var services = new ServiceCollection().BuildServiceProvider();
        var context = new FurionCacheEvictionContext("json-platform", assembly, loader, services);
        new FurionJsonCacheAnchor().Evict(context);

        var weakContext = new WeakReference(loader);
        loader.Unload();
        await Task.Yield();
        return weakContext;
    }

    /// <summary>
    /// 统计动态发射缓存里归属指定装载上下文的键数
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>归属键数</returns>
    private static int CountReflectionEmitKeysOwnedBy(AssemblyLoadContext loadContext)
    {
        const BindingFlags staticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags instanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        var jsonAssembly = typeof(JsonSerializerOptions).Assembly;
        var accessorType = jsonAssembly.GetType("System.Text.Json.Serialization.Metadata.ReflectionEmitCachingMemberAccessor", throwOnError: true)!;
        var resolverType = jsonAssembly.GetType("System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver", throwOnError: true)!;
        var accessor = resolverType.GetField("s_memberAccessor", staticMembers)?.GetValue(null);
        if (accessor is null)
        {
            var memberAccessorType = jsonAssembly.GetType("System.Text.Json.Serialization.Metadata.MemberAccessor", throwOnError: true)!;
            accessor = memberAccessorType.GetField("s_instance", staticMembers)!.GetValue(null)!;
        }

        var cacheBox = accessorType.GetField("_cache", instanceMembers)!.GetValue(accessor)!;
        var dictionary = (IDictionary)cacheBox.GetType().GetField("_cache", instanceMembers)!.GetValue(cacheBox)!;

        var count = 0;
        foreach (var key in dictionary.Keys)
        {
            if (key is not null && EmitKeyReferencesContext(key, loadContext))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 判断动态发射缓存键是否引用指定装载上下文的类型
    /// </summary>
    /// <param name="key">缓存键</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>引用插件类型返回真</returns>
    private static bool EmitKeyReferencesContext(object key, AssemblyLoadContext loadContext)
    {
        foreach (var field in key.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            switch (field.GetValue(key))
            {
                case Type type when ReferenceEquals(AssemblyLoadContext.GetLoadContext(type.Assembly), loadContext):
                case MemberInfo member when member.DeclaringType is not null
                    && ReferenceEquals(AssemblyLoadContext.GetLoadContext(member.DeclaringType.Assembly), loadContext):
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 验证数据注解验证特性缓存按装载上下文精准剔除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DataAnnotationsAnchor_RemovesValidationStoreEntriesOwnedByPlugin(CancellationToken cancellationToken)
    {
        var weakContext = await LoadDataAnnotationsEvictAndUnloadAsync();

        await AssertContextCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 验证可回收插件类型不进入类型描述符强引用表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MvcAnchor_LeavesNoStrongTypeDescriptorEntryOwnedByPlugin(CancellationToken cancellationToken)
    {
        var weakContext = await LoadTypeDescriptorEvictAndUnloadAsync();

        await AssertContextCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 验证 EF 内部服务提供者缓存按装载上下文精准剔除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EntityFrameworkAnchor_RemovesServiceProviderCacheEntriesOwnedByPlugin(CancellationToken cancellationToken)
    {
        var weakContext = await LoadEfEvictAndUnloadAsync();

        await AssertContextCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 在可回收上下文装载引用宿主 EF 的插件并构建模型
    /// </summary>
    /// <remarks>
    /// 插件装载上下文经默认上下文共享宿主已装载的 EF。
    /// 服务提供者缓存条目上的上下文类型归属插件装载上下文。
    /// </remarks>
    /// <param name="loader">可回收装载上下文</param>
    /// <returns>插件上下文类型</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<Type> LoadEfAnchorPluginContext(AssemblyLoadContext loader)
    {
        const string source = """
            using Microsoft.EntityFrameworkCore;
            namespace Plugin
            {
                public sealed class PluginDbContext : DbContext
                {
                    public PluginDbContext(DbContextOptions<PluginDbContext> options) : base(options) { }
                    public DbSet<PluginRow> Rows => Set<PluginRow>();
                }
                public sealed class PluginRow { public int Id { get; set; } public string? Name { get; set; } }
            }
            """;
        var assemblyPath = Path.Combine(Path.GetTempPath(), "FurionEfAnchorPlugin-" + Guid.NewGuid().ToString("N") + ".dll");
        try
        {
            var syntaxTree = CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest));
            var compilation = CSharpCompilation.Create(
                "FurionEfAnchorPlugin",
                [syntaxTree],
                FurionTestPluginCompiler.BuildReferences().Values,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug, nullableContextOptions: NullableContextOptions.Enable));
            using (var stream = new MemoryStream())
            {
                var result = compilation.Emit(stream);
                await Assert.That(result.Success).IsTrue();
                File.WriteAllBytes(assemblyPath, stream.ToArray());
            }

            var assembly = loader.LoadFromAssemblyPath(assemblyPath);
            var contextType = assembly.GetType("Plugin.PluginDbContext", throwOnError: true)!;
            var optionsBuilderType = typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType);
            var builder = Activator.CreateInstance(optionsBuilderType)!;
            var useSqlite = typeof(SqliteDbContextOptionsBuilderExtensions).GetMethods()
                .First(static method => method.Name == nameof(SqliteDbContextOptionsBuilderExtensions.UseSqlite)
                    && method.IsGenericMethodDefinition
                    && method.GetParameters().Length == 3
                    && method.GetParameters()[1].ParameterType == typeof(string));
            useSqlite.MakeGenericMethod(contextType).Invoke(null, [builder, "Data Source=:memory:", null]);
            var options = optionsBuilderType.GetProperties().First(static property => property.Name == nameof(DbContextOptionsBuilder.Options) && property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(DbContextOptions<>)).GetValue(builder)!;
            using var db = (IDisposable)Activator.CreateInstance(contextType, options)!;
            _ = contextType.GetProperty("Rows")!.GetValue(db);
            return contextType;
        }
        finally
        {
            try
            {
                if (File.Exists(assemblyPath))
                {
                    File.Delete(assemblyPath);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>
    /// 等装载上下文在限定时间内被回收
    /// </summary>
    /// <param name="weakContext">装载上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertContextCollectedAsync(WeakReference weakContext, CancellationToken cancellationToken)
    {
        var deadline = Environment.TickCount64 + 30_000;
        while (weakContext.IsAlive && Environment.TickCount64 < deadline)
        {
            TestHelpers.WaitForCollection(weakContext);
            if (weakContext.IsAlive)
            {
                await Task.Delay(200, cancellationToken);
            }
        }

        await Assert.That(weakContext.IsAlive).IsFalse();
    }

    /// <summary>
    /// 验证 JSON 缓存锚点不改写 BCL 共享选项实例
    /// </summary>
    [Test]
    public async Task Evict_DoesNotReplaceSharedJsonOptions()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var assembly = typeof(FurionJsonCacheAnchor).Assembly;
        var context = new FurionCacheEvictionContext("json-anchor", assembly, AssemblyLoadContext.Default, services);
        var before = JsonSerializerOptions.Default;
        var web = JsonSerializerOptions.Web;
        var strict = JsonSerializerOptions.Strict;

        new FurionJsonCacheAnchor().Evict(context);

        await Assert.That(JsonSerializerOptions.Default).IsSameReferenceAs(before);
        await Assert.That(JsonSerializerOptions.Web).IsSameReferenceAs(web);
        await Assert.That(JsonSerializerOptions.Strict).IsSameReferenceAs(strict);
    }

    /// <summary>
    /// 验证字段改名时按形状找到依赖注入缓存
    /// </summary>
    [Test]
    public async Task ResolveDictionaryField_RenamedField_FindsByShape()
    {
        var host = new RenamedDiCacheHost();

        var field = FurionMvcCacheAnchor.ResolveDictionaryField(host, "_callSiteCache", "ServiceCallSite");

        await Assert.That(field).IsNotNull();
        await Assert.That(field.Name).IsEqualTo("_renamedCallSiteCache");
    }

    /// <summary>
    /// 字段改名的依赖注入缓存宿主
    /// </summary>
    private sealed class RenamedDiCacheHost
    {
        /// <summary>
        /// 改名后的调用点缓存
        /// </summary>
        private readonly Dictionary<ServiceIdentifier, ServiceCallSite> _renamedCallSiteCache = [];
    }

    /// <summary>
    /// 形状匹配用的服务标识
    /// </summary>
    /// <param name="Value">标识值</param>
    private readonly record struct ServiceIdentifier(int Value);

    /// <summary>
    /// 形状匹配用的调用点
    /// </summary>
    private sealed class ServiceCallSite;

    /// <summary>
    /// 测试用记录型缓存锚点
    /// </summary>
    /// <remarks>
    /// 替换真实缓存锚点，把 <c>Evict</c> 是否被调用与收到的插件标识存到公开属性。
    /// 测试读 <c>Called</c> 与 <c>OwnsPluginType</c> 断言释放器确实调用了锚点。
    /// </remarks>
    /// <param name="pluginType">插件类型</param>
    private sealed class RecordingAnchor(Type pluginType) : IFurionCacheAnchor
    {
        /// <summary>
        /// 是否被调用
        /// </summary>
        public bool Called { get; private set; }

        /// <summary>
        /// 收到的插件标识
        /// </summary>
        public string? PluginId { get; private set; }

        /// <summary>
        /// 插件类型归属判定结果
        /// </summary>
        public bool OwnsPluginType { get; private set; }

        /// <summary>
        /// 宿主类型归属判定结果
        /// </summary>
        public bool OwnsHostType { get; private set; }

        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
            Called = true;
            PluginId = context.PluginId;
            OwnsPluginType = context.Owns(pluginType);
            OwnsHostType = context.Owns(typeof(string));
        }
    }

    /// <summary>
    /// 测试用锚点，释放时报告必需剔除目标缺失
    /// </summary>
    /// <remarks>
    /// 释放时向上下文上报一个不存在的剔除目标 <c>Test.Missing.Target</c>。
    /// </remarks>
    private sealed class MissingTargetAnchor : IFurionCacheAnchor
    {
        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
            context.ReportMissingTarget("Test.Missing.Target");
        }
    }

    /// <summary>
    /// 测试用日志记录器，把每条消息收进列表
    /// </summary>
    /// <remarks>
    /// 替换空日志，<c>IsEnabled</c> 恒真，<c>Log</c> 只把格式化后的消息追加到 <c>Messages</c>。
    /// 测试断言日志里是否出现锚点失败或缺失目标的告警文本。
    /// </remarks>
    private sealed class ListLogger : ILogger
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

    /// <summary>
    /// 测试用锚点，释放时始终抛异常
    /// </summary>
    /// <remarks>
    /// 替换正常锚点，<c>Evict</c> 直接抛 <see cref="InvalidOperationException" />。
    /// </remarks>
    private sealed class ThrowingAnchor : IFurionCacheAnchor
    {
        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
            throw new InvalidOperationException("anchor failure");
        }
    }

    /// <summary>
    /// 可手动推进的时钟
    /// </summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        /// <summary>
        /// 当前时间
        /// </summary>
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => _now;

        /// <summary>
        /// 推进当前时间
        /// </summary>
        /// <param name="delta">推进量</param>
        public void Advance(TimeSpan delta) => _now += delta;
    }

    /// <summary>
    /// 执行期间把时钟推过释放预算的锚点
    /// </summary>
    /// <remarks>
    /// 必须放在锚点序列中间，否则预算不会在锚点执行中途耗尽。
    /// </remarks>
    /// <param name="clock">可手动推进的时钟</param>
    private sealed class AdvancingAnchor(ManualTimeProvider clock) : IFurionCacheAnchor
    {
        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            clock.Advance(TimeSpan.FromSeconds(10));
        }
    }

    /// <summary>
    /// 测试用锚点，释放时等同步信号放行
    /// </summary>
    /// <remarks>
    /// 替换正常锚点，<c>Evict</c> 在内部锁上等待，不调用 <c>Release</c> 就一直挂住。
    /// 同步信号最多等 30 秒，测试漏放行时最迟 30 秒自行解除。
    /// 测试结束必须调用 <c>Release</c> 放行，否则用例挂死。
    /// </remarks>
    private sealed class HangingAnchor : IFurionCacheAnchor
    {
        /// <summary>
        /// 归属判定用的插件类型
        /// </summary>
        private readonly Type pluginType;

        /// <summary>
        /// 阻塞信号
        /// </summary>
        private readonly ManualResetEventSlim _gate = new();

        /// <summary>
        /// 初始化挂起锚点
        /// </summary>
        /// <param name="pluginType">归属判定用的插件类型</param>
        public HangingAnchor(Type pluginType) => this.pluginType = pluginType;

        /// <summary>
        /// 放行阻塞的释放线程
        /// </summary>
        public void Release()
        {
            _gate.Set();
            _gate.Dispose();
        }

        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
            _gate.Wait(TimeSpan.FromSeconds(30));
            _ = context.Owns(pluginType);
        }
    }

    /// <summary>
    /// 模型绑定器工厂假实现，暴露并发字典供断言
    /// </summary>
    /// <remarks>
    /// 替换真实模型绑定器工厂，<c>CreateBinder</c> 不实现，返回为空。
    /// <c>Table</c> 是并发字典，释放后应为空。
    /// </remarks>
    private sealed class FakeBinderFactory : IModelBinderFactory
    {
        /// <summary>
        /// 待清空的类型缓存表
        /// </summary>
        public ConcurrentDictionary<int, int> Table { get; } = new();

        /// <inheritdoc />
        public IModelBinder CreateBinder(ModelBinderFactoryContext context) => null!;
    }

    /// <summary>
    /// 无锁诊断监听器宿主夹具
    /// </summary>
    /// <remarks>
    /// 只有监听器集合字段，没有可解析的锁对象，模拟运行时锁字段改名或移除。
    /// 锚点取不到锁时不改写静态表。
    /// </remarks>
    private static class LocklessListenerHost
    {
        /// <summary>
        /// 监听器集合
        /// </summary>
        public static readonly List<FixtureListener> Listeners = [];
    }

    /// <summary>
    /// 锁存在但集合种类不可移除的诊断监听器宿主夹具
    /// </summary>
    /// <remarks>
    /// 锁字段按锚点的命名约定可解析，监听器集合却是只读集合，移除必然失败。
    /// </remarks>
    private static class ReadOnlyListenerHost
    {
        /// <summary>
        /// 监听器集合的锁对象
        /// </summary>
        public static readonly object ListenersLock = new();

        /// <summary>
        /// 只读监听器集合
        /// </summary>
        public static IReadOnlyList<FixtureListener> Listeners = Array.AsReadOnly(Array.Empty<FixtureListener>());
    }

    /// <summary>
    /// 监听器夹具
    /// </summary>
    /// <remarks>
    /// 委托字段指向插件程序集里的方法，锚点按委托判定监听器归属被卸载插件。
    /// </remarks>
    private sealed class FixtureListener
    {
        /// <summary>
        /// 指向插件代码的委托
        /// </summary>
        public Delegate? Callback;
    }

    /// <summary>
    /// 无锁事件监听器宿主夹具
    /// </summary>
    /// <remarks>
    /// 只有 <c>s_Listeners</c> 链表头字段，没有锁访问器也没有事件源列表。
    /// 锚点取不到锁时不遍历链表，不释放监听器。
    /// </remarks>
    private static class LocklessEventListenerHost
    {
        /// <summary>
        /// 监听器链表头
        /// </summary>
        public static EventListener? s_Listeners;
    }

    /// <summary>
    /// 链表字段形状不对的事件监听器宿主夹具
    /// </summary>
    /// <remarks>
    /// 锁字段可解析，但 <c>s_Listeners</c> 声明为 <c>object</c>，找不到 <c>m_Next</c> 后继字段。
    /// </remarks>
    private static class MismatchedEventListenerHost
    {
        /// <summary>
        /// 监听器静态表锁
        /// </summary>
        public static readonly object s_EventSourceCreatedLock = new();

        /// <summary>
        /// 形状不对的监听器链表头
        /// </summary>
        public static object? s_Listeners;
    }

    /// <summary>
    /// 把日志转交固定记录器的日志提供器
    /// </summary>
    /// <remarks>
    /// 测试只需要收集告警文本，不区分类别，<c>CreateLogger</c> 一律返回同一个记录器。
    /// </remarks>
    /// <param name="logger">日志记录器</param>
    private sealed class ListLoggerProvider(ILogger logger) : ILoggerProvider
    {
        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => logger;

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// 测试用可回收程序集加载上下文
    /// </summary>
    /// <remarks>
    /// ALC 是 .NET 装载插件 dll 的独立容器。
    /// 按可回收创建，<c>Load</c> 返回为空，共享运行时程序集由默认上下文解析。
    /// 测试结束必须调用 <c>Unload</c> 并等垃圾回收确认 ALC 被回收。
    /// </remarks>
    private sealed class CollectiblePluginContext : AssemblyLoadContext
    {
        /// <summary>
        /// 创建可回收装载上下文
        /// </summary>
        public CollectiblePluginContext()
            : base("plugin-cache-anchor-test-" + Guid.NewGuid().ToString("N"), isCollectible: true)
        {
        }

        /// <inheritdoc />
        protected override Assembly? Load(AssemblyName assemblyName) => null;

        /// <inheritdoc />
        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => IntPtr.Zero;
    }
}

/// <summary>
/// 插件数据传输类型程序集夹具，全类编译一次
/// </summary>
/// <remarks>
/// 在临时目录编译只含私有类型的程序集，供 JSON 与 MVC 用例装载。
/// 夹具随测试类创建一次，<c>Dispose</c> 时删除编译输出的临时目录。
/// </remarks>
public sealed class PluginDtoFixture : IDisposable
{
    /// <summary>
    /// 临时目录
    /// </summary>
    private readonly string _directory;

    /// <summary>
    /// 创建夹具并编译插件程序集
    /// </summary>
    public PluginDtoFixture()
    {
        _directory = TestHelpers.CreateTempDirectory();
        AssemblyPath = Path.Combine(_directory, "PluginDto.dll");
        CompilePluginDtoAssembly(AssemblyPath);
    }

    /// <summary>
    /// 插件程序集路径
    /// </summary>
    public string AssemblyPath { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        TestHelpers.TryDeleteDirectory(_directory);
    }

    /// <summary>
    /// 编译只含私有数据传输类型的插件程序集
    /// </summary>
    /// <param name="path">输出程序集路径</param>
    private static void CompilePluginDtoAssembly(string path)
    {
        const string source = """
            namespace Plugin
            {
                public sealed class PluginDto
                {
                    public int Heartbeats { get; set; }
                    public long Pings { get; set; }
                    public string? Name { get; set; }
                }

                public delegate object PluginProbe();

                public static class PluginCallbacks
                {
                    public static int Count;

                    public static void Reset() => Count = 0;

                    public static void OnProcessExit(object? sender, System.EventArgs args) => Count++;

                    public static void OnUnobservedTask(object? sender, System.Threading.Tasks.UnobservedTaskExceptionEventArgs args) => Count++;

                    public static void OnCancelKeyPress(object? sender, System.ConsoleCancelEventArgs args) => Count++;

                    public static System.Reflection.Assembly? OnResolving(System.Runtime.Loader.AssemblyLoadContext context, System.Reflection.AssemblyName name) => null;

                    public static void OnNetworkAddressChanged(object? sender, System.EventArgs args) => Count++;

                    public static void OnRefreshed(System.ComponentModel.RefreshEventArgs args) => Count++;

                    public static int Observe() => Count++;

                    public static void OnInstrumentPublished(System.Diagnostics.Metrics.Instrument instrument, System.Diagnostics.Metrics.MeterListener listener)
                    {
                        Count++;
                        listener.EnableMeasurementEvents(instrument);
                    }

                    public static void OnDiagnosticListener(System.Diagnostics.DiagnosticListener listener) => Count++;

                    public static bool ShouldListenTo(System.Diagnostics.ActivitySource source) { Count++; return true; }
                }

                public sealed class PinnedEventListener : System.Diagnostics.Tracing.EventListener
                {
                    protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource eventSource)
                        => EnableEvents(eventSource, System.Diagnostics.Tracing.EventLevel.LogAlways);

                    protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs eventData) => PluginCallbacks.Count++;
                }

                [System.Diagnostics.Tracing.EventSource(Name = "Furion-Pinned-Test")]
                public sealed class PinnedEventSource : System.Diagnostics.Tracing.EventSource
                {
                    public void WriteTick() => WriteEvent(1, PluginCallbacks.Count);
                }

                public sealed class PinnedTraceListener : System.Diagnostics.TraceListener
                {
                    public override void Write(string? message) => PluginCallbacks.Count++;

                    public override void WriteLine(string? message) => PluginCallbacks.Count++;
                }
            }
            """;
        var syntaxTree = CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest));
        var references = FurionTestPluginCompiler.BuildReferences().Values.ToList();
        var compilation = CSharpCompilation.Create(
            "PluginDto",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug, nullableContextOptions: NullableContextOptions.Enable));

        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Fail.Unless(result.Success, "the PluginDto test assembly did not compile");
        File.WriteAllBytes(path, stream.ToArray());
    }
}
