// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 万级真实插件装卸循环的规模测试
/// </summary>
/// <remarks>
/// 每个插件都在独立装载上下文里安装、激活与卸载。
/// 每批装载真实插件后整批卸载，确认装载上下文全部回收。
/// 规模与构建配置挂钩，Release 一万次，Debug 缩小档。
/// </remarks>
[Category(FurionTestCategories.Scale)]
[ParallelLimiter<FurionHostParallelLimit>]
public sealed class FurionPluginRealAlcChurnTests
{
    /// <summary>
    /// 真实装卸总次数，默认按构建配置
    /// </summary>
    private static readonly int s_totalCycles = ReadTotalCycles();

    /// <summary>
    /// 同时存活的真实插件数，默认 64
    /// </summary>
    private const int WindowSize = 64;

    /// <summary>
    /// 单批装载上下文回收的最长等待时间，默认 30 秒
    /// </summary>
    private static readonly TimeSpan s_reclaimCeiling = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 整个用例的挂死上限，默认 40 分钟
    /// </summary>
    /// <remarks>
    /// 超过上限即判定用例未结束。
    /// </remarks>
    private static readonly TimeSpan s_totalCeiling = TimeSpan.FromMinutes(40);

    /// <summary>
    /// 真实插件入口程序集名
    /// </summary>
    private const string EntryAssembly = "Furion.TestPlugin.dll";

    /// <summary>
    /// 随入口程序集一起装载的文件
    /// </summary>
    private static readonly string[] s_bundleFiles =
    [
        EntryAssembly,
        "Furion.TestPlugin.deps.json",
        "Furion.TestPlugin.Dependency.dll"
    ];

    /// <summary>
    /// 读取真实装卸总次数
    /// </summary>
    /// <remarks>
    /// 优先取测试参数 <c>real-alc-churn</c>。
    /// 其次取环境变量 <c>FURION_REAL_ALC_CHURN</c>。
    /// 都没有时按构建配置取一万或 128。
    /// </remarks>
    /// <returns>真实装卸总次数</returns>
    private static int ReadTotalCycles() =>
        TestParameters.GetPositiveInt("real-alc-churn", "FURION_REAL_ALC_CHURN") ?? TestHelpers.ScaleSize(10_000, 128);

    /// <summary>
    /// 验证连续万次真实装卸每批回收且零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    public async Task TenThousandRealInstallUninstallCycles_ReclaimEveryWindow_LeaveNoResidue(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = null,
                StartupTimeout = TimeSpan.FromSeconds(30),
                ShutdownTimeout = TimeSpan.FromSeconds(30),
                UnloadPollInterval = TimeSpan.FromMilliseconds(1),
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        };

        using var graph = await HostGraph.Build(options);
        var registry = graph.Registry;
        var host = graph.Host;
        var endpoints = graph.EndpointSource;

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var baseline = GC.GetTotalMemory(true);
        var gen2Before = GC.CollectionCount(2);
        var stopwatch = Stopwatch.StartNew();

        var completed = 0;
        while (completed < s_totalCycles)
        {
            if (stopwatch.Elapsed > s_totalCeiling)
            {
                throw new TimeoutException($"real ALC churn exceeded the {s_totalCeiling} ceiling after {completed}/{s_totalCycles} cycles");
            }

            var currentWindow = Math.Min(WindowSize, s_totalCycles - completed);
            var contexts = await RunOneWindowAsync(graph, currentWindow, completed, cancellationToken);
            await AssertWindowReclaimedAsync(contexts, cancellationToken);

            completed += currentWindow;
            if (completed % WindowSize == 0 || completed == s_totalCycles)
            {
                var progress = $"progress={completed}/{s_totalCycles} elapsed={stopwatch.Elapsed.TotalSeconds:n1}s per-cycle={stopwatch.Elapsed.TotalMilliseconds / completed:n1}ms";
                TestContext.Current!.Output.WriteLine($"DIAG real-alc-churn {progress}");
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "furion-real-alc-churn-progress.txt"), progress);
            }
        }

        var elapsed = stopwatch.Elapsed;
        var gen2 = GC.CollectionCount(2) - gen2Before;
        await Assert.That(registry.Installed).IsEmpty();
        await Assert.That(host.GetAssemblies()).IsEmpty();
        await Assert.That(endpoints.Endpoints).IsEmpty();

        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        var resident = GC.GetTotalMemory(true) - baseline;

        TestContext.Current!.Output.WriteLine(
            $"DIAG real-alc-churn items={s_totalCycles} elapsed={elapsed.TotalSeconds:n1}s gen2={gen2} resident+={resident / 1024.0 / 1024:n1}MB");
        TestHelpers.AssertWithinTimingBudget(elapsed, s_totalCeiling, $"real ALC churn at {s_totalCycles} cycles");
        await Assert.That(resident < 64L * 1024 * 1024).IsTrue().Because($"real ALC churn held {resident / 1024.0 / 1024:n1}MB after all cycles; expected under 64MB");
    }

    /// <summary>
    /// 装一批真实插件，整批卸载后取弱引用
    /// </summary>
    /// <param name="graph">宿主测试图</param>
    /// <param name="window">本批插件数</param>
    /// <param name="offset">已处理次数，区分批次标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本批装载上下文的弱引用清单</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference>> RunOneWindowAsync(HostGraph graph, int window, int offset, CancellationToken cancellationToken)
    {
        var registry = graph.Registry;
        var host = graph.Host;
        var endpoints = graph.EndpointSource;

        for (var slot = 0; slot < window; slot++)
        {
            using var package = CreateRuntimePackage(PluginId(offset, slot));
            var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
        }

        await Assert.That(registry.Installed).Count().IsEqualTo(window);
        await Assert.That(host.GetAssemblies()).Count().IsEqualTo(window);
        await Assert.That(endpoints.Endpoints).Count().IsEqualTo(window);

        var contexts = await CaptureLoadContexts(host, window, offset);

        for (var slot = 0; slot < window; slot++)
        {
            await registry.UninstallAsync(PluginId(offset, slot), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        }

        await registry.DrainReclamationsAsync(null, cancellationToken);
        await Assert.That(registry.Installed).IsEmpty();
        await Assert.That(host.GetAssemblies()).IsEmpty();
        await Assert.That(endpoints.Endpoints).IsEmpty();
        return contexts;
    }

    /// <summary>
    /// 在限时内确认一批装载上下文全部回收
    /// </summary>
    /// <remarks>
    /// 反复触发回收并复查弱引用，超过单批回收上限仍未回收即判定失败，不无限等待。
    /// </remarks>
    /// <param name="contexts">装载上下文弱引用清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertWindowReclaimedAsync(List<WeakReference> contexts, CancellationToken cancellationToken)
    {
        var deadline = Environment.TickCount64 + (long)s_reclaimCeiling.TotalMilliseconds;
        var backoff = TimeSpan.FromMilliseconds(10);
        while (contexts.Any(static reference => reference.IsAlive) && Environment.TickCount64 < deadline)
        {
            TestHelpers.ForceFullCollection();
            await Task.Delay(backoff, cancellationToken);
            backoff = TimeSpan.FromMilliseconds(Math.Min(backoff.TotalMilliseconds * 2, 200));
        }

        await Assert.That(contexts).All(reference => !(reference.IsAlive));
    }

    /// <summary>
    /// 捕获一批已装载插件的装载上下文弱引用
    /// </summary>
    /// <param name="host">运行时宿主</param>
    /// <param name="window">本批插件数</param>
    /// <param name="offset">已处理次数</param>
    /// <returns>装载上下文弱引用清单</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference>> CaptureLoadContexts(FurionPluginRuntimeHost host, int window, int offset)
    {
        var contexts = new List<WeakReference>(window);
        for (var slot = 0; slot < window; slot++)
        {
            var assembly = host.GetAssembly(PluginId(offset, slot));
            await Assert.That(assembly).IsNotNull();
            contexts.Add(new WeakReference(AssemblyLoadContext.GetLoadContext(assembly!)!));
        }

        return contexts;
    }

    /// <summary>
    /// 用真实插件程序集打出插件包
    /// </summary>
    /// <remarks>
    /// 返回的流由调用方释放。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>包流</returns>
    private static MemoryStream CreateRuntimePackage(string pluginId)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Entry = EntryAssembly
        };

        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            foreach (var file in s_bundleFiles)
            {
                WriteEntry(zip, file, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file)));
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 写入包条目
    /// </summary>
    /// <param name="zip">包归档</param>
    /// <param name="path">条目路径</param>
    /// <param name="content">条目字节</param>
    private static void WriteEntry(ZipArchive zip, string path, byte[] content)
    {
        var entry = zip.CreateEntry(path);
        using var target = entry.Open();
        target.Write(content, 0, content.Length);
    }

    /// <summary>
    /// 构建某批某个槽位的插件标识
    /// </summary>
    /// <param name="offset">已处理次数</param>
    /// <param name="slot">槽位</param>
    /// <returns>插件标识</returns>
    private static string PluginId(int offset, int slot) => "churn-" + (offset + slot).ToString("D6");
}
