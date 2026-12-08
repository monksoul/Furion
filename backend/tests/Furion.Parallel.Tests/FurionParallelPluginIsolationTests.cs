// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Furion.Parallel.Tests;

/// <summary>
/// 并行装载与卸载隔离测试
/// </summary>
/// <remarks>
/// 本程序集不带程序集级 <c>[NotInParallel]</c>，用例与类内任务按默认并行执行。
/// 每个用例各自建立可回收装载上下文装载同一插件入口。
/// </remarks>
public sealed class FurionParallelPluginIsolationTests
{
    /// <summary>
    /// 并行装载数
    /// </summary>
    private const int ParallelLoads = 8;

    /// <summary>
    /// 验证并行装载同一插件入口时每个上下文各自装载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ParallelLoad_SameEntry_EachContextLoadsItsOwnAssembly(CancellationToken cancellationToken)
    {
        var entry = FixtureEntryPath();
        var contexts = new List<FurionPluginLoadContext>();
        var assemblies = new List<Assembly>();
        var gate = new Lock();

        await Task.WhenAll(Enumerable.Range(0, ParallelLoads).Select(index => Task.Run(() =>
        {
            var context = new FurionPluginLoadContext("parallel-load-" + index, entry);
            var assembly = context.LoadFromAssemblyPath(entry);
            lock (gate)
            {
                contexts.Add(context);
                assemblies.Add(assembly);
            }
        }, cancellationToken)));

        await Assert.That(contexts).Count().IsEqualTo(ParallelLoads);
        await Assert.That(assemblies.Distinct().Count()).IsEqualTo(ParallelLoads)
            .Because("each collectible context must load its own assembly instance");
        await Assert.That(assemblies.Select(static assembly => assembly.GetName().Name).Distinct().Single())
            .IsEqualTo("Furion.TestPlugin");
        await Assert.That(contexts.Select(static context => context.Name).Distinct().Count()).IsEqualTo(ParallelLoads);

        foreach (var context in contexts)
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证并发装载同名插件标识时上下文互不覆盖
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ParallelLoad_SamePluginId_EachContextStaysIndependent(CancellationToken cancellationToken)
    {
        var entry = FixtureEntryPath();
        var contexts = new List<FurionPluginLoadContext>();
        var loadedTypes = new List<Type>();
        var gate = new Lock();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var context = new FurionPluginLoadContext("parallel-identical-id", entry);
            var assembly = context.LoadFromAssemblyPath(entry);
            var probeType = assembly.GetTypes().FirstOrDefault(static type => type.Name.Contains("Plugin", StringComparison.Ordinal))
                ?? assembly.GetTypes()[0];
            lock (gate)
            {
                contexts.Add(context);
                loadedTypes.Add(probeType);
            }
        }, cancellationToken)));

        await Assert.That(contexts).Count().IsEqualTo(4);
        await Assert.That(loadedTypes.Distinct().Count()).IsEqualTo(4)
            .Because("same plugin id must not collapse contexts into one shared instance");
        await Assert.That(loadedTypes.Select(static type => type.Assembly).Distinct().Count()).IsEqualTo(4);

        foreach (var context in contexts)
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证部分上下文卸载时其他上下文继续装载不受影响
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unload_WhileOtherContextsLoad_DoesNotDisturbThem(CancellationToken cancellationToken)
    {
        var entry = FixtureEntryPath();
        var survivors = new List<(FurionPluginLoadContext Context, Assembly Assembly)>();
        var unloaded = new List<WeakReference>();

        for (var index = 0; index < 4; index++)
        {
            var context = new FurionPluginLoadContext("parallel-survivor-" + index, entry);
            survivors.Add((context, context.LoadFromAssemblyPath(entry)));
        }

        var upcoming = new List<FurionPluginLoadContext>();
        await Task.WhenAll(
            Task.Run(() =>
            {
                for (var index = 0; index < 4; index++)
                {
                    var context = new FurionPluginLoadContext("parallel-upcoming-" + index, entry);
                    _ = context.LoadFromAssemblyPath(entry);
                    upcoming.Add(context);
                }
            }, cancellationToken),
            Task.Run(() =>
            {
                foreach (var (context, _) in survivors.Take(2))
                {
                    unloaded.Add(new WeakReference(context));
                    context.Unload();
                }
            }, cancellationToken));

        await Assert.That(upcoming).Count().IsEqualTo(4);
        await Assert.That(survivors.Skip(2).Select(static pair => pair.Assembly).Distinct().Count()).IsEqualTo(2);
        await Assert.That(survivors.Skip(2).SelectMany(static pair => pair.Assembly.GetTypes())).IsNotEmpty();

        foreach (var (context, _) in survivors.Skip(2))
        {
            context.Unload();
        }

        foreach (var context in upcoming)
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证卸载后的上下文最终可被回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ParallelUnload_WeakReferences_AreReleased(CancellationToken cancellationToken)
    {
        var entry = FixtureEntryPath();
        var weak = await LoadAndUnloadConcurrentlyAsync(entry, cancellationToken);
        await ConfirmCollectedAsync(weak, cancellationToken);
    }

    /// <summary>
    /// 并发装载后依次卸载并返回上下文弱引用
    /// </summary>
    /// <param name="entry">插件入口路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>上下文弱引用集合</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference>> LoadAndUnloadConcurrentlyAsync(string entry, CancellationToken cancellationToken)
    {
        var contexts = new List<FurionPluginLoadContext>();
        var gate = new Lock();
        await Task.WhenAll([.. Enumerable.Range(0, 4).Select(index => Task.Run(() =>
        {
            var context = new FurionPluginLoadContext("parallel-release-" + index, entry);
            _ = context.LoadFromAssemblyPath(entry);
            lock (gate)
            {
                contexts.Add(context);
            }
        }, cancellationToken))]);

        var weak = contexts.Select(static context => new WeakReference(context)).ToList();
        foreach (var context in contexts)
        {
            context.Unload();
        }

        contexts.Clear();
        return weak;
    }

    /// <summary>
    /// 等待弱引用全部失效
    /// </summary>
    /// <param name="references">上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task ConfirmCollectedAsync(List<WeakReference> references, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (references.All(static reference => !reference.IsAlive))
            {
                return;
            }

            await Task.Yield();
        }

        await Assert.That(references.Count(static reference => reference.IsAlive)).IsEqualTo(0)
            .Because("unloaded collectible contexts must be reclaimed after parallel load and unload");
    }

    /// <summary>
    /// 取并行夹具入口程序集路径
    /// </summary>
    /// <returns>入口程序集完整路径</returns>
    /// <exception cref="FileNotFoundException">夹具程序集未复制到测试输出目录时抛出</exception>
    private static string FixtureEntryPath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "parallel-plugin", "Furion.TestPlugin.dll");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The parallel plugin fixture was not copied to the test output directory.", path);
        }

        return path;
    }
}
