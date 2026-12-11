// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using System.Reflection.Emit;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件装载上下文的程序集解析测试
/// </summary>
/// <remarks>
/// 契约程序集与共享框架程序集始终共享默认上下文。
/// 插件自带同名依赖各自装载，互不可见。
/// 未自带依赖回退默认上下文。
/// </remarks>
public sealed class FurionPluginLoadContextResolutionTests
{
    /// <summary>
    /// 验证缺失卫星程序集返回空，由运行库回退
    /// </summary>
    [Test]
    public async Task Load_MissingSatellite_ReturnsNullForRuntimeFallback()
    {
        var context = new FurionPluginLoadContext("test-plugin", typeof(FurionPluginLoadContextResolutionTests).Assembly.Location);
        var method = typeof(FurionPluginLoadContext).GetMethod("ResolveByDefault", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var result = method.Invoke(context, [new AssemblyName("Furion.TestPlugin.resources") { CultureName = "fr" }]);

        await Assert.That(result).IsNull().Because("satellite resource misses are optional and the runtime owns the neutral resource fallback.");
    }

    /// <summary>
    /// 验证空路径不属于平台面
    /// </summary>
    [Test]
    public async Task IsSharedFrameworkAssemblyPath_Empty_ReturnsFalse() => await Assert.That(FurionPluginLoadContext.IsSharedFrameworkAssemblyPath("")).IsFalse();

    /// <summary>
    /// 验证宿主自身 bin 目录不属于平台面
    /// </summary>
    [Test]
    public async Task IsSharedFrameworkAssemblyPath_HostBinDirectory_ReturnsFalse() => await Assert.That(FurionPluginLoadContext.IsSharedFrameworkAssemblyPath(typeof(FurionPluginLoadContextResolutionTests).Assembly.Location)).IsFalse();

    /// <summary>
    /// 验证共享框架目录下路径属于平台面
    /// </summary>
    [Test]
    public async Task IsSharedFrameworkAssemblyPath_UnderSharedRoot_ReturnsTrue()
    {
        var sharedRoot = Path.GetDirectoryName(RuntimeEnvironment.GetRuntimeDirectory())!;

        await Assert.That(FurionPluginLoadContext.IsSharedFrameworkAssemblyPath(Path.Combine(sharedRoot, "fake.dll"))).IsTrue();
    }

    /// <summary>
    /// 验证平台面之外路径返回假
    /// </summary>
    [Test]
    public async Task IsSharedFrameworkAssemblyPath_Outside_ReturnsFalse()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await Assert.That(FurionPluginLoadContext.IsSharedFrameworkAssemblyPath(Path.Combine(directory, "demo.dll"))).IsFalse();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证契约程序集始终共享默认上下文
    /// </summary>
    [Test]
    public async Task Load_ContractAssembly_SharesDefaultContext()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var assembly = context.LoadFromAssemblyName(new AssemblyName("Furion.Abstractions"));

            await Assert.That(assembly).IsSameReferenceAs(typeof(IFurionPlugin).Assembly);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证已注册共享契约始终共享默认上下文
    /// </summary>
    [Test]
    public async Task Load_RegisteredSharedContract_SharesDefaultContext()
    {
        const string contract = "Furion.Tests.ProviderContract";
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, contract + ".dll"), Path.Combine(directory, contract + ".dll"));
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));
            FurionSharedContracts.Refresh("shared-alc-test", [contract]);
            try
            {
                var assembly = context.LoadFromAssemblyName(new AssemblyName(contract));

                await Assert.That(assembly.GetName().Name).IsEqualTo(contract);
                await Assert.That(AssemblyLoadContext.GetLoadContext(assembly)).IsEqualTo(AssemblyLoadContext.Default);
                await Assert.That(FurionSharedContracts.Resolve(contract, directory)).IsSameReferenceAs(assembly);
            }
            finally
            {
                FurionSharedContracts.Remove("shared-alc-test");
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证共享框架程序集不分裂
    /// </summary>
    [Test]
    public async Task Load_SharedFrameworkAssembly_SharesDefaultContext()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var assembly = context.LoadFromAssemblyName(new AssemblyName("System.Collections"));

            await Assert.That(assembly).IsSameReferenceAs(Assembly.Load("System.Collections"));
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证共享框架程序集未装入默认上下文时按默认上下文装载
    /// </summary>
    [Test]
    public async Task Load_SharedFrameworkAssemblyNotLoaded_FallsBackToDefaultContextLoad()
    {
        var assemblyName = new[] { "System.Formats.Cbor", "System.Text.Encodings.Web", "System.IO.Pipelines", "System.Diagnostics.EventLog" }
            .FirstOrDefault(name => !AssemblyLoadContext.Default.Assemblies.Any(assembly => string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal)));
        if (assemblyName is null)
        {
            Skip.Test("Every candidate shared framework assembly is already loaded in the default context.");
        }

        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var assembly = context.LoadFromAssemblyName(new AssemblyName(assemblyName!));

            await Assert.That(assembly).IsSameReferenceAs(Assembly.Load(assemblyName!));
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证自带依赖优先本目录副本而非宿主版本
    /// </summary>
    [Test]
    public async Task Load_OwnBundledCopy_PreferredOverHostLoaded()
    {
        var directory = TestHelpers.CreateTempDirectory();
        FurionPluginLoadContext? context = null;
        try
        {
            Assembly.Load(CreateLibrary(new Version(15, 0, 0, 0)));
            File.WriteAllBytes(Path.Combine(directory, "DepLib.dll"), CreateLibrary(new Version(13, 0, 0, 0)));
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var assembly = context.LoadFromAssemblyName(new AssemblyName("DepLib"));

            await Assert.That(assembly.GetName().Version).IsEqualTo(new Version(13, 0, 0, 0));
        }
        finally
        {
            UnloadAndDelete(context, directory);
        }
    }

    /// <summary>
    /// 验证两插件同名不同版本各装各的
    /// </summary>
    [Test]
    public async Task Load_TwoPlugins_SameNameDifferentVersions_LoadOwnCopies()
    {
        var directoryA = TestHelpers.CreateTempDirectory();
        var directoryB = TestHelpers.CreateTempDirectory();
        FurionPluginLoadContext? contextA = null;
        FurionPluginLoadContext? contextB = null;
        try
        {
            File.WriteAllBytes(Path.Combine(directoryA, "DepLib.dll"), CreateLibrary(new Version(1, 0, 0, 0)));
            File.WriteAllBytes(Path.Combine(directoryA, "demo.dll"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(directoryB, "DepLib.dll"), CreateLibrary(new Version(2, 0, 0, 0)));
            File.WriteAllBytes(Path.Combine(directoryB, "demo.dll"), [1, 2, 3]);
            contextA = new FurionPluginLoadContext("test-plugin", Path.Combine(directoryA, "demo.dll"));
            contextB = new FurionPluginLoadContext("test-plugin", Path.Combine(directoryB, "demo.dll"));

            var assemblyA = contextA.LoadFromAssemblyName(new AssemblyName("DepLib"));
            var assemblyB = contextB.LoadFromAssemblyName(new AssemblyName("DepLib"));

            await Assert.That(assemblyA.GetName().Version).IsEqualTo(new Version(1, 0, 0, 0));
            await Assert.That(assemblyB.GetName().Version).IsEqualTo(new Version(2, 0, 0, 0));
            await Assert.That(assemblyB).IsNotSameReferenceAs(assemblyA);
        }
        finally
        {
            UnloadAndDelete(contextA, directoryA);
            UnloadAndDelete(contextB, directoryB);
        }
    }

    /// <summary>
    /// 验证未自带依赖回退默认上下文
    /// </summary>
    [Test]
    public async Task Load_MissingBundledCopy_FallsBackToDefaultContext()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var assembly = context.LoadFromAssemblyName(new AssemblyName("Furion.Tests"));

            await Assert.That(assembly).IsSameReferenceAs(typeof(FurionPluginLoadContextResolutionTests).Assembly);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证标准共享框架布局解析到共享框架根
    /// </summary>
    [Test]
    public async Task ResolveSharedFrameworkRoot_StandardLayout_ReturnsSharedRoot()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var runtime = Path.Combine(root, "Microsoft.AspNetCore.App", "10.0.12");

            await Assert.That(FurionPluginLoadContext.ResolveSharedFrameworkRoot(runtime)).IsEqualTo(root);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(root, wait: true);
        }
    }

    /// <summary>
    /// 验证非共享框架布局不把宿主目录当作平台面
    /// </summary>
    [Test]
    public async Task ResolveSharedFrameworkRoot_OtherLayout_ReturnsNull()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var runtime = Path.Combine(root, "Custom.Host", "1.0");

            await Assert.That(FurionPluginLoadContext.ResolveSharedFrameworkRoot(runtime)).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(root, wait: true);
        }
    }

    /// <summary>
    /// 验证根路径不匹配共享框架布局时返回空
    /// </summary>
    [Test]
    public async Task ResolveSharedFrameworkRoot_RootPath_ReturnsNull()
    {
        var root = Path.GetPathRoot(AppContext.BaseDirectory)!;

        await Assert.That(FurionPluginLoadContext.ResolveSharedFrameworkRoot(root)).IsNull();
    }

    /// <summary>
    /// 验证空白运行时目录抛出参数异常
    /// </summary>
    [Test]
    public async Task ResolveSharedFrameworkRoot_Blank_ThrowsArgumentException()
    {
        var exception = (await Assert.That(() => FurionPluginLoadContext.ResolveSharedFrameworkRoot(" ")).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("runtimeDirectory");
    }

    /// <summary>
    /// 验证目录缺失时程序集名集合为空
    /// </summary>
    [Test]
    public async Task CollectSharedFrameworkAssemblies_MissingDirectory_ReturnsEmpty()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            await Assert.That(FurionPluginLoadContext.CollectSharedFrameworkAssemblies(Path.Combine(root, "ghost"))).IsEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(root, wait: true);
        }
    }

    /// <summary>
    /// 验证只收集当前加载的共享框架程序集
    /// </summary>
    [Test]
    public async Task CollectCurrentSharedFrameworkAssemblies_ContainsLoadedFrameworkAssemblies()
    {
        var names = FurionPluginLoadContext.CollectCurrentSharedFrameworkAssemblies();

        await Assert.That(names.AsEnumerable()).Contains("System.Private.CoreLib");
        await Assert.That(names.AsEnumerable()).Contains("Microsoft.AspNetCore.Http.Abstractions");
    }

    /// <summary>
    /// 验证按目录树收集程序集简单名
    /// </summary>
    [Test]
    public async Task CollectSharedFrameworkAssemblies_ReadsNestedDllNames()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var version = Path.Combine(root, "Microsoft.NETCore.App", "10.0.12");
            Directory.CreateDirectory(version);
            File.WriteAllBytes(Path.Combine(version, "System.Collections.dll"), [1]);
            File.WriteAllBytes(Path.Combine(version, "readme.txt"), [1]);
            var native = Path.Combine(version, "runtimes", "win-x64", "native");
            Directory.CreateDirectory(native);
            File.WriteAllBytes(Path.Combine(native, "Microsoft.Extensions.Logging.Abstractions.dll"), [1]);

            var names = FurionPluginLoadContext.CollectSharedFrameworkAssemblies(root);

            await Assert.That(names.OrderBy(static name => name, StringComparer.Ordinal)).IsEquivalentTo(["Microsoft.Extensions.Logging.Abstractions", "System.Collections"], CollectionOrdering.Matching);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(root, wait: true);
        }
    }

    /// <summary>
    /// 卸载上下文并带重试删除目录
    /// </summary>
    /// <param name="context">插件装载上下文，可为空</param>
    /// <param name="directory">目录路径</param>
    private static void UnloadAndDelete(FurionPluginLoadContext? context, string directory)
    {
        context?.Unload();
        TestHelpers.TryDeleteDirectory(directory);
    }

    /// <summary>
    /// 验证卫星程序集按文化子目录装载
    /// </summary>
    [Test]
    public async Task Load_SatelliteAssembly_LoadsFromCultureDirectory()
    {
        var directory = TestHelpers.CreateTempDirectory();
        FurionPluginLoadContext? context = null;
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            Directory.CreateDirectory(Path.Combine(directory, "zh-Hans"));
            File.WriteAllBytes(Path.Combine(directory, "zh-Hans", "DepLib.resources.dll"), CreateLibrary(new Version(1, 0, 0, 0), "DepLib.resources"));
            context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var assembly = context.LoadFromAssemblyName(new AssemblyName("DepLib.resources") { CultureName = "zh-Hans" });

            await Assert.That(assembly.GetName().Name).IsEqualTo("DepLib.resources");
        }
        finally
        {
            UnloadAndDelete(context, directory);
        }
    }

    /// <summary>
    /// 验证文化子目录未命中时交回运行库
    /// </summary>
    [Test]
    public async Task Load_SatelliteMissing_FallsBackToRuntimeResolution()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var exception = (await Assert.That(() => context.LoadFromAssemblyName(new AssemblyName("DepLib.resources") { CultureName = "fr-FR" })).ThrowsExactly<FileNotFoundException>())!;
            await Assert.That(exception.Message).DoesNotContain("Satellite assembly ").Because("the runtime owns missing-satellite diagnostics; the plugin context must stay silent.");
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
    /// <param name="name">程序集名，默认 DepLib</param>
    /// <returns>程序集字节</returns>
    private static byte[] CreateLibrary(Version version, string name = "DepLib")
    {
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name) { Version = version }, typeof(object).Assembly);
        var module = builder.DefineDynamicModule(name);
        module.DefineType(name + ".Marker", TypeAttributes.Public | TypeAttributes.Class).CreateType();
        using var stream = new MemoryStream();
        builder.Save(stream);
        return stream.ToArray();
    }
}
