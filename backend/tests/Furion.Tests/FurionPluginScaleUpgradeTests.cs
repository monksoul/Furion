// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 真实插件升级规模测试
/// </summary>
/// <remarks>
/// 在真实宿主上反复激活两个版本的插件程序集并卸载。
/// 每次激活后断言入口程序集加载，卸载后断言程序集不再由宿主持有。
/// </remarks>
[Category(FurionTestCategories.Scale)]
public sealed class FurionPluginScaleUpgradeTests
{
    /// <summary>
    /// 升级周期数
    /// </summary>
    private static readonly int s_cycles = TestHelpers.ScaleSize(10_000, 200);

    /// <summary>
    /// 验证万级真实激活/卸载升级周期且新版本入口可加载、旧装载上下文收到卸载信号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task TenThousandRealUpgradeCycles_NewVersionServesAndTriggersUnload(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            CopyFixture(directory, "Furion.TestPlugin.dll");
            CopyFixture(directory, "Furion.TestPlugin.deps.json");
            CopyFixture(directory, "Furion.TestPlugin.Dependency.dll");
            CopyFixture(directory, "Furion.Tests.HotInstallPlugin.dll");
            CopyFixture(directory, "Furion.Tests.HotInstallPlugin.deps.json");
            CopyFixtureIfExists(directory, "Furion.Tests.HotInstallPlugin.StaticWebAssets.xml");

            var v1 = CreateRecord(directory, "1.0.0", "Furion.TestPlugin.dll");
            var v2 = CreateRecord(directory, "2.0.0", "Furion.Tests.HotInstallPlugin.dll");
            var stopwatch = Stopwatch.StartNew();
            var cycles = new List<(WeakReference Context, TaskCompletionSource Unloaded)>(s_cycles);
            for (var index = 0; index < s_cycles; index++)
            {
                var record = index % 2 == 0 ? v1 : v2;
                cycles.Add(await RunCycleAsync(graph.Host, record, cancellationToken));
            }

            stopwatch.Stop();

            TestContext.Current!.Output.WriteLine($"DIAG real-upgrade cycles={s_cycles} elapsed={stopwatch.Elapsed.TotalSeconds:n1}s");
            await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromMinutes(38))
                .Because($"real plugin upgrade cycles took {stopwatch.Elapsed.TotalMinutes:F1} minutes");

            graph.Host.DisposeDegradedRuntimes();
            await Assert.That(graph.Host.DegradedRuntimeCount).IsEqualTo(0)
                .Because("host stop must release every retained runtime");
            var unloadedSignals = cycles.Count(static cycle => cycle.Unloaded.Task.IsCompleted);
            TestContext.Current!.Output.WriteLine($"DIAG unloaded-signals={unloadedSignals}/{cycles.Count}");
            await Assert.That(unloadedSignals).IsEqualTo(cycles.Count)
                .Because("every upgrade cycle must unload its load context; heap reclamation is verified by the dump-based drill, not by this in-process test");
            graph.Dispose();
        }
        finally
        {
            try
            {
                TestHelpers.TryDeleteDirectory(directory, wait: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// 执行一次真实激活与卸载，返回装载上下文弱引用
    /// </summary>
    /// <param name="host">运行时宿主</param>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>装载上下文弱引用与卸载信号</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference Context, TaskCompletionSource Unloaded)> RunCycleAsync(FurionPluginRuntimeHost host, FurionPluginRecord record, CancellationToken cancellationToken)
    {
        await host.ActivateAsync(record, cancellationToken);
        var assembly = host.GetAssembly(record.PluginId);
        await Assert.That(assembly).IsNotNull();

        var entryType = record.Entry == "Furion.Tests.HotInstallPlugin.dll"
            ? "Furion.Tests.HotInstallPlugin.HotDemoPlugin"
            : "Furion.TestPlugin.FurionTestPlugin";
        await Assert.That(assembly!.GetType(entryType, throwOnError: false)).IsNotNull();
        var context = AssemblyLoadContext.GetLoadContext(assembly)!;
        var unloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Unloading += _ => unloaded.TrySetResult();

        await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        await Assert.That(host.GetAssembly(record.PluginId)).IsNull();
        return (new WeakReference(context), unloaded);
    }

    /// <summary>
    /// 从测试输出目录复制插件夹具
    /// </summary>
    /// <param name="directory">目标目录</param>
    /// <param name="fileName">文件名</param>
    /// <returns>复制结果</returns>
    private static FileInfo CopyFixture(string directory, string fileName)
    {
        var source = Path.Combine(AppContext.BaseDirectory, fileName);
        var destination = Path.Combine(directory, fileName);
        File.Copy(source, destination, overwrite: true);
        return new FileInfo(destination);
    }

    /// <summary>
    /// 复制存在的插件夹具，缺失时跳过
    /// </summary>
    /// <param name="directory">目标目录</param>
    /// <param name="fileName">文件名</param>
    private static void CopyFixtureIfExists(string directory, string fileName)
    {
        var source = Path.Combine(AppContext.BaseDirectory, fileName);
        if (File.Exists(source))
        {
            File.Copy(source, Path.Combine(directory, fileName), overwrite: true);
        }
    }

    /// <summary>
    /// 构造升级前后的插件记录
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <param name="version">版本</param>
    /// <param name="entry">入口程序集文件名</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string installPath, string version, string entry) => new()
    {
        PluginId = "scale-upgrade",
        Manifest = TestHelpers.Manifest("scale-upgrade", version: version, entry: entry),
        State = FurionPluginState.Enabled,
        InstallPath = installPath,
        InstalledAtUtc = DateTimeOffset.UtcNow,
        Entry = entry
    };
}
