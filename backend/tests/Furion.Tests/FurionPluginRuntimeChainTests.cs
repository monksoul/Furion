// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Routing;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 中等数量真实插件包的安装与卸载测试
/// </summary>
/// <remarks>
/// 插件包由真实插件程序集打出，安装后激活并调用端点，卸载后端点与安装记录都要归零。
/// 装载上下文是 .NET 隔离程序集的容器，卸载后必须回收。
/// 按 Scale 分类运行，单个插件卸载回收等待约三秒。
/// </remarks>
[Category(FurionTestCategories.Scale)]
public sealed class FurionPluginRuntimeChainTests
{
    /// <summary>
    /// 真实装载链路的插件数量
    /// </summary>
    private static readonly int s_chainScale = ReadScale();

    /// <summary>
    /// 读取装载链路的插件数量
    /// </summary>
    /// <remarks>
    /// 可用 <c>FURION_RUNTIME_CHAIN_PLUGINS</c> 覆盖，默认 256。
    /// </remarks>
    /// <returns>插件数量</returns>
    private static int ReadScale() => TestParameters.GetPositiveInt("runtime-chain-plugins", "FURION_RUNTIME_CHAIN_PLUGINS") ?? 256;

    /// <summary>
    /// 真实插件程序集名
    /// </summary>
    private const string EntryAssembly = "Furion.TestPlugin.dll";

    /// <summary>
    /// 插件包内随入口程序集一起打包的文件名
    /// </summary>
    private static readonly string[] s_bundleFiles =
    [
        EntryAssembly,
        "Furion.TestPlugin.deps.json",
        "Furion.TestPlugin.Dependency.dll"
    ];

    /// <summary>
    /// 验证规模档真实插件包全链路装卸并回收装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    public async Task MidScale_RealPackages_InstallActivateInvokeUninstallFullChain(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = null,
                StartupTimeout = TimeSpan.FromSeconds(30),
                ShutdownTimeout = TimeSpan.FromSeconds(30),
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        };
        ReportMemory("baseline-process");
        using var graph = await HostGraph.Build(options);
        var registry = graph.Registry;
        var host = graph.Host;
        var endpoints = graph.EndpointSource;
        ReportMemory("baseline-host");

        var stopwatch = Stopwatch.StartNew();
        Report($"DIAG runtime-chain phase=install-start items={s_chainScale}");
        for (var index = 0; index < s_chainScale; index++)
        {
            using var package = CreateRuntimePackage(PluginId(index));
            var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
            if ((index + 1) % 100 == 0 || index + 1 == s_chainScale)
            {
                Report($"DIAG runtime-chain phase=install progress={index + 1}/{s_chainScale} elapsed={stopwatch.Elapsed.TotalSeconds:n1}s");
            }
        }

        var installElapsed = stopwatch.Elapsed;
        await Assert.That(registry.Installed).Count().IsEqualTo(s_chainScale);
        await Assert.That(host.GetAssemblies()).Count().IsEqualTo(s_chainScale);
        await Assert.That(endpoints.Endpoints).Count().IsEqualTo(s_chainScale);
        ReportMemory("activated");

        stopwatch.Restart();
        foreach (var endpoint in endpoints.Endpoints)
        {
            var body = await InvokeEndpointAsync(graph.Root, (await Assert.That(endpoint).IsTypeOf<RouteEndpoint>())!, cancellationToken);
            await Assert.That(body).Contains("\"hello\"");
        }

        var invokeElapsed = stopwatch.Elapsed;
        ReportMemory("invoked");
        var contexts = await CaptureLoadContexts(host, s_chainScale);

        stopwatch.Restart();
        Report($"DIAG runtime-chain phase=uninstall-start items={s_chainScale}");
        for (var index = 0; index < s_chainScale; index++)
        {
            await registry.UninstallAsync(PluginId(index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
            if ((index + 1) % 100 == 0 || index + 1 == s_chainScale)
            {
                Report($"DIAG runtime-chain phase=uninstall progress={index + 1}/{s_chainScale} elapsed={stopwatch.Elapsed.TotalSeconds:n1}s per-item={stopwatch.Elapsed.TotalMilliseconds / (index + 1):n1}ms");
            }
        }

        var uninstallElapsed = stopwatch.Elapsed;
        await registry.DrainReclamationsAsync(null, cancellationToken);
        var reclamationElapsed = stopwatch.Elapsed;
        Report($"DIAG runtime-chain items={s_chainScale} install={installElapsed.TotalSeconds:n1}s invoke={invokeElapsed.TotalSeconds:n1}s uninstall={uninstallElapsed.TotalSeconds:n1}s reclaimed={reclamationElapsed.TotalSeconds:n1}s");
        ReportMemory("uninstalled");
        await Assert.That(registry.Installed).IsEmpty();
        await Assert.That(host.GetAssemblies()).IsEmpty();
        await Assert.That(endpoints.Endpoints).IsEmpty();

        var installRoot = Path.Combine(graph.TempDir, options.PluginHost.InstallDirectory);
        for (var attempt = 0; attempt < 120 && Enumerable.Range(0, s_chainScale).Any(index => Directory.Exists(Path.Combine(installRoot, PluginId(index)))); attempt++)
        {
            await Task.Delay(250, cancellationToken);
        }

        await Assert.That(Enumerable.Range(0, s_chainScale).All(index => !Directory.Exists(Path.Combine(installRoot, PluginId(index))))).IsTrue()
            .Because("uninstalling with RemoveData must delete every plugin install directory.");

        for (var attempt = 0; attempt < 120 && contexts.Any(static reference => reference.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            if (contexts.Any(static reference => reference.IsAlive))
            {
                await Task.Delay(250, cancellationToken);
            }
        }

        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        ReportMemory("reclaimed");
        await Assert.That(contexts).All(reference => !(reference.IsAlive));
    }

    /// <summary>
    /// 验证内存探针报告常驻内存且卸载后回收装载上下文
    /// </summary>
    /// <remarks>
    /// 由 <c>FURION_MEMORY_PROBE_PLUGINS</c> 指定插件数量，未设置时标记跳过，不参与常规门禁。
    /// <c>FURION_MEMORY_PROBE_UNINSTALL</c> 为 0 时只测装载侧常驻成本，跳过卸载阶段。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.MemoryProbe)]
    public async Task Scale_MemoryProbe_ReportsResidentCostAndReclaim(CancellationToken cancellationToken)
    {
        var scale = TestParameters.GetPositiveInt("memory-probe-plugins", "FURION_MEMORY_PROBE_PLUGINS") ?? 0;
        if (scale <= 0)
        {
            Skip.Test("Pass --test-parameter memory-probe-plugins=<count> to run this memory probe.");
        }

        var uninstall = TestParameters.GetBoolean("memory-probe-uninstall", "FURION_MEMORY_PROBE_UNINSTALL", defaultValue: true);
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = null,
                StartupTimeout = TimeSpan.FromMinutes(5),
                ShutdownTimeout = TimeSpan.FromMinutes(5),
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        };

        ReportMemory("baseline-process");
        using var graph = await HostGraph.Build(options);
        var registry = graph.Registry;
        var host = graph.Host;
        ReportMemory("baseline-host");

        var stopwatch = Stopwatch.StartNew();
        for (var index = 0; index < scale; index++)
        {
            using var package = CreateRuntimePackage(PluginId(index));
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            if ((index + 1) % 1000 == 0 || index + 1 == scale)
            {
                Report($"DIAG memory-probe phase=install progress={index + 1}/{scale} elapsed={stopwatch.Elapsed.TotalSeconds:n1}s");
            }
        }

        Report($"DIAG memory-probe scale={scale} load={stopwatch.Elapsed.TotalSeconds:n1}s");
        ReportMemory("activated");
        await Assert.That(registry.Installed).Count().IsEqualTo(scale);

        if (!uninstall)
        {
            return;
        }

        var contexts = await CaptureLoadContexts(host, scale);
        stopwatch.Restart();
        for (var index = 0; index < scale; index++)
        {
            await registry.UninstallAsync(PluginId(index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        }

        var uninstallElapsed = stopwatch.Elapsed;
        await registry.DrainReclamationsAsync(null, cancellationToken);
        Report($"DIAG memory-probe scale={scale} uninstall={uninstallElapsed.TotalSeconds:n1}s reclaimed={(stopwatch.Elapsed - uninstallElapsed).TotalSeconds:n1}s");
        ReportMemory("uninstalled");

        for (var attempt = 0; attempt < 240 && contexts.Any(static reference => reference.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            if (contexts.Any(static reference => reference.IsAlive))
            {
                await Task.Delay(250, cancellationToken);
            }
        }

        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        ReportMemory("reclaimed");
        await Assert.That(contexts).All(reference => !(reference.IsAlive));
    }

    /// <summary>
    /// 验证反复装卸各轮的常驻内存与装载上下文回收
    /// </summary>
    /// <remarks>
    /// 由 <c>FURION_MEMORY_LOOP_PLUGINS</c> 指定每轮插件数、<c>FURION_MEMORY_LOOP_ROUNDS</c> 指定轮数，未设置时标记跳过，不参与常规门禁。
    /// 每轮激活就位与卸载回收后各记录一次工作集、私有字节与 GC 指标。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.MemoryProbe)]
    public async Task Loop_MemoryProbe_ReportsResidualAcrossRounds(CancellationToken cancellationToken)
    {
        var scale = TestParameters.GetPositiveInt("memory-loop-plugins", "FURION_MEMORY_LOOP_PLUGINS") ?? 0;
        if (scale <= 0)
        {
            Skip.Test("Pass --test-parameter memory-loop-plugins=<count> to run this loop probe.");
        }

        var rounds = TestParameters.GetPositiveInt("memory-loop-rounds", "FURION_MEMORY_LOOP_ROUNDS") ?? 10;
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = null,
                StartupTimeout = TimeSpan.FromMinutes(5),
                ShutdownTimeout = TimeSpan.FromMinutes(5),
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        };

        ReportMemory("loop-baseline-process");
        using var graph = await HostGraph.Build(options);
        var registry = graph.Registry;
        var host = graph.Host;
        ReportMemory("loop-baseline-host");

        for (var round = 0; round < rounds; round++)
        {
            var stopwatch = Stopwatch.StartNew();
            for (var index = 0; index < scale; index++)
            {
                using var package = CreateRuntimePackage(PluginId(index));
                await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            }

            var loadElapsed = stopwatch.Elapsed;
            await Assert.That(registry.Installed).Count().IsEqualTo(scale);
            ReportMemory($"loop-round{round}-activated");
            var contexts = await CaptureLoadContexts(host, scale);

            stopwatch.Restart();
            for (var index = 0; index < scale; index++)
            {
                await registry.UninstallAsync(PluginId(index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
            }

            await registry.DrainReclamationsAsync(null, cancellationToken);
            var uninstallElapsed = stopwatch.Elapsed;

            var attempts = 0;
            for (; attempts < 240 && contexts.Any(static reference => reference.IsAlive); attempts++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                if (contexts.Any(static reference => reference.IsAlive))
                {
                    await Task.Delay(250, cancellationToken);
                }
            }

            GC.Collect(2, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
            ReportMemory($"loop-round{round}-uninstalled");
            Report($"DIAG memory-loop round={round} scale={scale} load={loadElapsed.TotalSeconds:n1}s uninstall={uninstallElapsed.TotalSeconds:n1}s gcAttempts={attempts}");
            await Assert.That(registry.Installed).IsEmpty();
            await Assert.That(contexts).All(reference => !(reference.IsAlive));
        }
    }

    /// <summary>
    /// 调用插件端点请求委托并读回响应正文
    /// </summary>
    /// <param name="services">请求服务提供器</param>
    /// <param name="endpoint">插件端点</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应正文</returns>
    private static async Task<string> InvokeEndpointAsync(IServiceProvider services, RouteEndpoint endpoint, CancellationToken cancellationToken)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();
        await endpoint.RequestDelegate!(context);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    /// <summary>
    /// 捕获全部已装载插件的装载上下文弱引用
    /// </summary>
    /// <param name="host">运行时宿主</param>
    /// <param name="scale">插件数量</param>
    /// <returns>装载上下文弱引用清单</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference>> CaptureLoadContexts(FurionPluginRuntimeHost host, int scale)
    {
        var references = new List<WeakReference>(scale);
        for (var index = 0; index < scale; index++)
        {
            var assembly = host.GetAssembly(PluginId(index));
            await Assert.That(assembly).IsNotNull();
            references.Add(new WeakReference(AssemblyLoadContext.GetLoadContext(assembly!)!));
        }

        return references;
    }

    /// <summary>
    /// 输出进度并追加到日志文件
    /// </summary>
    /// <remarks>
    /// 日志文件路径取 <c>FURION_RUNTIME_CHAIN_LOG</c>，未设置时只写入测试输出。
    /// 进程被终止时仍可从日志读到已完成进度与耗时。
    /// </remarks>
    /// <param name="message">进度文本</param>
    private static void Report(string message)
    {
        TestContext.Current!.Output.WriteLine(message);
        var path = TestParameters.GetString("runtime-chain-log", "FURION_RUNTIME_CHAIN_LOG");
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                File.AppendAllText(path, message + Environment.NewLine);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// 输出进程工作集、私有字节与 GC 指标
    /// </summary>
    /// <remarks>
    /// 工作集与私有字节取自进程快照，托管堆、提交字节与暂停时间取自 GC。
    /// 暂停时间为进程启动至今的累计值，除以阶段耗时即这个阶段 GC 暂停占比。
    /// </remarks>
    /// <param name="tag">阶段标记</param>
    private static void ReportMemory(string tag)
    {
        var process = Process.GetCurrentProcess();
        process.Refresh();
        var info = GC.GetGCMemoryInfo();
        var workingSet = process.WorkingSet64 / (1024.0 * 1024.0);
        var privateBytes = process.PrivateMemorySize64 / (1024.0 * 1024.0);
        var managedHeap = GC.GetTotalMemory(forceFullCollection: false) / (1024.0 * 1024.0);
        var committed = info.TotalCommittedBytes / (1024.0 * 1024.0);
        var pauseTotal = GC.GetTotalPauseDuration().TotalMilliseconds;
        Report($"DIAG runtime-chain mem phase={tag} ws={workingSet:n1}MB private={privateBytes:n1}MB gcheap={managedHeap:n1}MB committed={committed:n1}MB pauseTotal={pauseTotal:n0}ms");
    }

    /// <summary>
    /// 用真实插件程序集打出插件包
    /// </summary>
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
    /// 构建插件标识
    /// </summary>
    /// <param name="index">序号</param>
    /// <returns>插件标识</returns>
    private static string PluginId(int index) => "chain-runtime-" + index.ToString("D4");
}
