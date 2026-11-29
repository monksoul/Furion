// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件程序集装载器的测试集合
/// </summary>
/// <remarks>
/// 覆盖入口文件越界、参数校验、入口缺失与入口构造异常四类装载场景，并验证入口构造失败时卸载装载上下文。
/// 装载失败都包装为携带装载上下文弱引用的装载失败抛激活异常，原始异常保留为内部异常。
/// 入口构造挂死的用例借助测试挂起门模拟阻塞，看门狗到期后放弃装载并抛出超时异常。
/// 本类用例串行执行。
/// </remarks>
[ParallelLimiter<FurionHostParallelLimit>]
public sealed class FurionPluginAssemblyLoaderTests
{
    /// <summary>
    /// 入口文件越出安装目录时抛出参数异常
    /// </summary>
    [Test]
    public async Task Load_EscapingEntryFile_ThrowsArgumentException()
    {
        var directory = TestHelpers.CreateTempDirectory();

        var exception = (await Assert.That(() => FurionPluginAssemblyLoader.Load("demo", directory, Path.Combine("..", "escaped.dll"))).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("entryFile");
        await Assert.That(exception.Message).Contains("escapes the plugin install directory");
    }

    /// <summary>
    /// 插件标识、安装路径或入口文件为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Load_InvalidArguments_Throw()
    {
        var directory = TestHelpers.CreateTempDirectory();

        var exception = (await Assert.That(() => FurionPluginAssemblyLoader.Load(" ", directory, "demo.dll")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => FurionPluginAssemblyLoader.Load("demo", " ", "demo.dll")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("installPath");
        var exception3 = (await Assert.That(() => FurionPluginAssemblyLoader.Load("demo", directory, " ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("entryFile");
    }

    /// <summary>
    /// 入口文件不存在时抛出文件未找到异常
    /// </summary>
    [Test]
    public async Task Load_MissingEntryFile_ThrowsFileNotFoundException()
    {
        var directory = TestHelpers.CreateTempDirectory();

        var exception = (await Assert.That(() => FurionPluginAssemblyLoader.Load("demo", directory, "ghost.dll")).ThrowsExactly<FileNotFoundException>())!;

        await Assert.That(exception.FileName).IsEqualTo(Path.Combine(directory, "ghost.dll"));
    }

    /// <summary>
    /// 插件入口构造失败时抛出原异常并卸载装载上下文
    /// </summary>
    [Test]
    public async Task Load_EntryConstructorFailure_UnloadsContext()
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "plugin.cs"), ThrowingEntrySource);
        var entry = FurionTestPluginCompiler.Compile(directory, "throwingplugin", ["plugin.cs"]);

        var attempt = (await Assert.That(() => FurionPluginAssemblyLoader.Load("throwingplugin", directory, entry)).ThrowsExactly<FurionPluginActivationAttemptException>())!;

        var exception = (await Assert.That(attempt.InnerException).IsTypeOf<InvalidOperationException>())!;
        await Assert.That(exception.Message).IsEqualTo("constructor failure");
        await Assert.That(attempt.UnloadDeferred).IsFalse();
    }

    /// <summary>
    /// 插件入口构造挂死时在激活限时内放弃，抛出看门狗超时且不卡住装载线程
    /// </summary>
    [Test]
    public async Task Load_HangingEntryConstructor_AbandonsWithinTimeout()
    {
        const string gateName = "FurionLoaderHang_8f3c2a91";
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "plugin.cs"), HangingEntrySource);
        var entry = FurionTestPluginCompiler.Compile(directory, "hangingplugin", ["plugin.cs"]);
        FurionTestHangGate.Reset(gateName);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var attempt = (await Assert.That(() => FurionPluginAssemblyLoader.Load("hangingplugin", directory, entry, TimeSpan.FromMilliseconds(200), NullLogger.Instance, TimeProvider.System)).ThrowsExactly<FurionPluginActivationAttemptException>())!;
            stopwatch.Stop();

            var exception = (await Assert.That(attempt.InnerException).IsTypeOf<FurionPluginOperationException>())!;
            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
            await Assert.That(attempt.UnloadDeferred).IsTrue();
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(10)).IsTrue().Because($"The hanging plugin entry must be abandoned within the configured 200ms timeout, but took {stopwatch.Elapsed.TotalSeconds:0.##}s.");
        }
        finally
        {
            FurionTestHangGate.Remove(gateName);
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 构造函数立即抛错的插件入口源码
    /// </summary>
    private const string ThrowingEntrySource = """
        public sealed class ThrowingPlugin : Furion.Plugins.Registry.IFurionPlugin
        {
            public ThrowingPlugin() => throw new System.InvalidOperationException("constructor failure");

            public System.Threading.Tasks.Task StartAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

            public System.Threading.Tasks.Task StopAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;
        }
        """;

    /// <summary>
    /// 构造函数在测试挂起门上阻塞的插件入口源码，模拟入口构造挂死
    /// </summary>
    private const string HangingEntrySource = """
        public sealed class HangingPlugin : Furion.Plugins.Registry.IFurionPlugin
        {
            public HangingPlugin()
            {
                Furion.Tests.FurionTestHangGate.Wait("FurionLoaderHang_8f3c2a91");
            }

            public System.Threading.Tasks.Task StartAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

            public System.Threading.Tasks.Task StopAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;
        }
        """;
}
