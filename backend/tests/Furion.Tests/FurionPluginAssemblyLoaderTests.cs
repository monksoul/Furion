// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using System.Reflection.Emit;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件程序集装载器的测试集合
/// </summary>
/// <remarks>
/// 覆盖装载参数、入口缺失、构造失败与符号损坏场景。
/// 装载失败包装为携带装载上下文弱引用的激活异常，原始异常保留为内部异常。
/// 入口构造挂死时看门狗到期后放弃装载。
/// </remarks>
public sealed class FurionPluginAssemblyLoaderTests
{
    /// <summary>
    /// 验证入口文件越出安装目录时抛参数异常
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
    /// 验证插件标识、安装路径或入口文件为空时抛参数异常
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
    /// 验证入口文件不存在时抛文件未找到异常
    /// </summary>
    [Test]
    public async Task Load_MissingEntryFile_ThrowsFileNotFoundException()
    {
        var directory = TestHelpers.CreateTempDirectory();

        var exception = (await Assert.That(() => FurionPluginAssemblyLoader.Load("demo", directory, "ghost.dll")).ThrowsExactly<FileNotFoundException>())!;

        await Assert.That(exception.FileName).IsEqualTo(Path.Combine(directory, "ghost.dll"));
    }

    /// <summary>
    /// 验证入口构造失败时包装为激活异常并卸载装载上下文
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
    /// 验证入口构造挂死时在限时内放弃并抛出看门狗超时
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
    /// 可正常构造的插件入口源码
    /// </summary>
    private const string SimpleEntrySource = """
        public sealed class SimplePlugin : Furion.Plugins.Registry.IFurionPlugin
        {
            public System.Threading.Tasks.Task StartAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

            public System.Threading.Tasks.Task StopAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;
        }
        """;

    /// <summary>
    /// 验证符号文件损坏时仍装载程序集
    /// </summary>
    [Test]
    public async Task Load_CorruptSymbols_StillLoadsAssembly()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "plugin.cs"), SimpleEntrySource);
            var entry = FurionTestPluginCompiler.Compile(directory, "pdbplugin", ["plugin.cs"]);
            File.WriteAllBytes(Path.ChangeExtension(entry, ".pdb"), [1, 2, 3, 4]);

            var loaded = FurionPluginAssemblyLoader.Load("pdbplugin", directory, entry);
            try
            {
                await Assert.That(loaded.Assembly.GetName().Name).EndsWith("pdbplugin");
                await Assert.That(loaded.Instance).IsNotNull();
            }
            finally
            {
                loaded.LoadContext.Unload();
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证装载器把宿主提供程序集清单传给装载上下文
    /// </summary>
    [Test]
    public async Task Load_HostAssemblies_SharedWithDefaultContext()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var name = "Furion.LoaderHostProbe" + Guid.NewGuid().ToString("N");
            var hostAssembly = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(CreateLibrary(new Version(15, 0, 0, 0), name)));
            File.WriteAllBytes(Path.Combine(directory, name + ".dll"), CreateLibrary(new Version(13, 0, 0, 0), name));
            File.WriteAllText(Path.Combine(directory, "plugin.cs"), SimpleEntrySource);
            var entry = FurionTestPluginCompiler.Compile(directory, "hostedplugin", ["plugin.cs"]);

            var loaded = FurionPluginAssemblyLoader.Load("hostedplugin", directory, entry, hostAssemblies: [name]);
            try
            {
                var assembly = loaded.LoadContext.LoadFromAssemblyName(new AssemblyName(name));
                await Assert.That(assembly).IsSameReferenceAs(hostAssembly);
            }
            finally
            {
                loaded.LoadContext.Unload();
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 创建同名测试程序集
    /// </summary>
    /// <param name="version">程序集版本</param>
    /// <param name="name">程序集名</param>
    /// <returns>程序集字节</returns>
    private static byte[] CreateLibrary(Version version, string name)
    {
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name) { Version = version }, typeof(object).Assembly);
        var module = builder.DefineDynamicModule(name);
        module.DefineType(name + ".Marker", TypeAttributes.Public | TypeAttributes.Class).CreateType();
        using var stream = new MemoryStream();
        builder.Save(stream);
        return stream.ToArray();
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
    /// 构造函数在测试挂起门上阻塞的插件入口源码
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
