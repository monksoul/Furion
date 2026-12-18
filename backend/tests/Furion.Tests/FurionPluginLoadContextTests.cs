// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Reflection.Emit;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件装载上下文的装载与探测测试
/// </summary>
/// <remarks>
/// 覆盖构造校验、原生库探测与同名依赖隔离。
/// 原生库按插件目录与运行时目录探测，未命中交回默认探测。
/// </remarks>
public sealed class FurionPluginLoadContextTests
{
    /// <summary>
    /// 验证越出插件目录的原生库候选被丢弃
    /// </summary>
    [Test]
    public async Task GetUnmanagedProbePaths_EscapingName_IsDropped()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var name = Path.Combine("..", "..", "..", "..", "..", "evil.dll");
            var paths = FurionPluginLoadContext.GetUnmanagedProbePaths(directory, name);

            await Assert.That(paths).IsEmpty()
                .Because("a native library name that escapes the plugin directory must never be probed.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证空白参数抛出参数异常并指出参数名
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="entryPath">入口路径</param>
    /// <param name="expectedParamName">期望的参数名</param>
    [Test]
    [Arguments("test-plugin", " ", "entryPath")]
    [Arguments(" ", "demo.dll", "pluginId")]
    public async Task Ctor_BlankArgument_ThrowsArgumentException(string pluginId, string entryPath, string expectedParamName)
    {
        var exception = (await Assert.That(() => new FurionPluginLoadContext(pluginId, entryPath)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo(expectedParamName);
    }

    /// <summary>
    /// 验证装载上下文携带插件标识
    /// </summary>
    [Test]
    public async Task Ctor_CarriesPluginId()
    {
        var context = new FurionPluginLoadContext("acme-jobs", Path.Combine(Path.GetTempPath(), "demo.dll"));
        await Assert.That(context.PluginId).IsEqualTo("acme-jobs");
    }

    /// <summary>
    /// 验证三参构造按传入槽位设置挂载槽
    /// </summary>
    [Test]
    public async Task Ctor_WithMount_SetsMount()
    {
        var context = new FurionPluginLoadContext("acme-admin", Path.Combine(Path.GetTempPath(), "demo.dll"), FurionPluginMountSlot.Admin);
        try
        {
            await Assert.That(context.Mount).IsEqualTo(FurionPluginMountSlot.Admin);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证双参构造的挂载槽默认为插件槽
    /// </summary>
    [Test]
    public async Task Ctor_DefaultMount_IsPlugin()
    {
        var context = new FurionPluginLoadContext("acme-jobs", Path.Combine(Path.GetTempPath(), "demo.dll"));
        try
        {
            await Assert.That(context.Mount).IsEqualTo(FurionPluginMountSlot.Plugin);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证原生库探测路径覆盖插件目录与运行时目录
    /// </summary>
    [Test]
    public async Task GetUnmanagedProbePaths_PluginAndRuntimeDirectories()
    {
        var paths = FurionPluginLoadContext.GetUnmanagedProbePaths("C:\\plugins\\demo", "e_sqlite3.dll");
        await Assert.That(paths).Count().IsEqualTo(2);
        await Assert.That(paths[0]).IsEqualTo(Path.Combine("C:\\plugins\\demo", "e_sqlite3.dll"));
        await Assert.That(paths[1]).EndsWith("e_sqlite3.dll");
        await Assert.That(paths[1]).Contains("runtimes");
    }

    /// <summary>
    /// 验证 runtimes 目录只枚举当前系统的运行时标识
    /// </summary>
    [Test]
    public async Task GetUnmanagedProbePaths_WithRuntimesDirectory_OnlyEnumeratesCurrentOsRids()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "runtimes", "win-x64", "native"));
            Directory.CreateDirectory(Path.Combine(directory, "runtimes", "linux-x64", "native"));
            Directory.CreateDirectory(Path.Combine(directory, "runtimes", "linux-musl-x64", "native"));
            Directory.CreateDirectory(Path.Combine(directory, "runtimes", "osx-arm64", "native"));

            var paths = FurionPluginLoadContext.GetUnmanagedProbePaths(directory, "native.bin");

            Func<string, bool> hasRid = rid => paths.Any(path => path.Replace('\\', '/').Contains("runtimes/" + rid + "/native/", StringComparison.Ordinal));
            if (OperatingSystem.IsWindows())
            {
                await Assert.That(hasRid("win-x64")).IsTrue();
                await Assert.That(hasRid("linux-x64")).IsFalse();
                await Assert.That(hasRid("osx-arm64")).IsFalse();
            }
            else if (OperatingSystem.IsLinux())
            {
                await Assert.That(hasRid("linux-x64")).IsTrue();
                await Assert.That(hasRid("linux-musl-x64")).IsTrue();
                await Assert.That(hasRid("win-x64")).IsFalse();
                await Assert.That(hasRid("osx-arm64")).IsFalse();
            }
            else if (OperatingSystem.IsMacOS())
            {
                await Assert.That(hasRid("osx-arm64")).IsTrue();
                await Assert.That(hasRid("win-x64")).IsFalse();
                await Assert.That(hasRid("linux-x64")).IsFalse();
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证运行时标识按当前操作系统过滤
    /// </summary>
    [Test]
    public async Task RidMatchesCurrentOs_FiltersByOperatingSystem()
    {
        var win = FurionPluginLoadContext.RidMatchesCurrentOs("win-x64");
        var linux = FurionPluginLoadContext.RidMatchesCurrentOs("linux-musl-x64");
        var osx = FurionPluginLoadContext.RidMatchesCurrentOs("osx-arm64");
        if (OperatingSystem.IsWindows())
        {
            await Assert.That(win).IsTrue();
            await Assert.That(linux).IsFalse();
            await Assert.That(osx).IsFalse();
        }
        else if (OperatingSystem.IsLinux())
        {
            await Assert.That(win).IsFalse();
            await Assert.That(linux).IsTrue();
            await Assert.That(osx).IsFalse();
        }
        else if (OperatingSystem.IsMacOS())
        {
            await Assert.That(win).IsFalse();
            await Assert.That(linux).IsFalse();
            await Assert.That(osx).IsTrue();
        }
    }

    /// <summary>
    /// 验证单个候选原生库装载失败时继续探测下一候选
    /// </summary>
    [Test]
    public async Task TryLoadFromDirectory_FirstCandidateFails_ContinuesToNext()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var first = Path.Combine(directory, "flib");
            var second = Path.Combine(directory, "flib.dll");
            File.WriteAllBytes(first, [1]);
            File.WriteAllBytes(second, [1]);
            var attempted = new List<string>();

            Func<string, IntPtr> loader = path =>
            {
                attempted.Add(path);
                if (string.Equals(path, first, StringComparison.Ordinal))
                {
                    throw new BadImageFormatException();
                }

                return (IntPtr)1234;
            };

            var handle = FurionPluginLoadContext.TryLoadFromDirectory(directory, "flib", loader);

            await Assert.That(handle).IsEqualTo((IntPtr)1234);
            await Assert.That(attempted).Contains(first);
            await Assert.That(attempted).Contains(second);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证插件目录内的原生库被装载
    /// </summary>
    [Test]
    public async Task TryLoadUnmanagedDll_PluginDirectoryCopy_Loads()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.Copy(LocateRealNativeLibrary(), Path.Combine(directory, NativeLibraryFileName("demo-native-root")));
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));
            var handle = context.TryLoadUnmanagedDll("demo-native-root");
            await Assert.That(handle).IsNotEqualTo(IntPtr.Zero);
            NativeLibrary.Free(handle);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证运行时目录内的原生库被装载
    /// </summary>
    [Test]
    public async Task TryLoadUnmanagedDll_RuntimeDirectoryCopy_Loads()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var runtimeDirectory = Path.Combine(directory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native");
            Directory.CreateDirectory(runtimeDirectory);
            File.Copy(LocateRealNativeLibrary(), Path.Combine(runtimeDirectory, NativeLibraryFileName("demo-native-rid")));
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));
            var handle = context.TryLoadUnmanagedDll("demo-native-rid");
            await Assert.That(handle).IsNotEqualTo(IntPtr.Zero);
            NativeLibrary.Free(handle);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证未命中的原生库返回零值交回默认探测
    /// </summary>
    [Test]
    public async Task TryLoadUnmanagedDll_Missing_ReturnsZero()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));
            await Assert.That(context.TryLoadUnmanagedDll("definitely-missing-lib.dll")).IsEqualTo(IntPtr.Zero);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证同名私有依赖在两个插件装载上下文中各自装载且互不可见
    /// </summary>
    /// <remarks>
    /// 同一依赖按各自插件目录解析到独立装载上下文。
    /// </remarks>
    [Test]
    public async Task Load_SameNamedDependencyInTwoContexts_StaysIsolated()
    {
        var dependencyFileName = "Furion.TestPlugin.Dependency.dll";
        var dependencySource = Path.Combine(AppContext.BaseDirectory, dependencyFileName);
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var directoryA = Path.Combine(root, "plugin-a");
            var directoryB = Path.Combine(root, "plugin-b");
            Directory.CreateDirectory(directoryA);
            Directory.CreateDirectory(directoryB);
            var entryA = Path.Combine(directoryA, dependencyFileName);
            var entryB = Path.Combine(directoryB, dependencyFileName);
            File.Copy(dependencySource, entryA);
            File.Copy(dependencySource, entryB);

            var contextA = new FurionPluginLoadContext("test-plugin", entryA);
            var contextB = new FurionPluginLoadContext("test-plugin", entryB);

            var assemblyA = contextA.LoadFromAssemblyName(new AssemblyName("Furion.TestPlugin.Dependency"));
            var assemblyB = contextB.LoadFromAssemblyName(new AssemblyName("Furion.TestPlugin.Dependency"));

            await Assert.That(assemblyB).IsNotSameReferenceAs(assemblyA);
            await Assert.That(AssemblyLoadContext.GetLoadContext(assemblyA)).IsEqualTo(contextA);
            await Assert.That(AssemblyLoadContext.GetLoadContext(assemblyB)).IsEqualTo(contextB);
            await Assert.That(AssemblyLoadContext.GetLoadContext(assemblyA)).IsNotEqualTo(AssemblyLoadContext.Default);
            await Assert.That(assemblyA.Location).IsEqualTo(entryA);
            await Assert.That(assemblyB.Location).IsEqualTo(entryB);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(root);
        }
    }

    /// <summary>
    /// 验证契约桶登记宿主程序集名时也不装载插件目录副本
    /// </summary>
    /// <remarks>
    /// 契约桶可能登记框架程序集名，装载时仍须优先共享默认上下文。
    /// </remarks>
    [Test]
    public async Task Load_SharedContractNameOfHostAssembly_NeverLoadsPluginCopy()
    {
        var name = new[]
            {
                "System.Text.Encodings.Web",
                "System.IO.Pipelines",
                "System.Diagnostics.EventLog",
                "System.Formats.Asn1",
                "System.Net.Http.Json"
            }
            .FirstOrDefault(candidate =>
                FurionPluginLoadContext.SharedFrameworkAssemblies.Value.Contains(candidate)
                && !AssemblyLoadContext.Default.Assemblies.Any(assembly =>
                    string.Equals(assembly.GetName().Name, candidate, StringComparison.Ordinal)));
        if (name is null)
        {
            Skip.Test("Every candidate framework assembly is already loaded in the default context.");
        }

        var frameworkAssemblyName = name!;
        var directory = TestHelpers.CreateTempDirectory();
        FurionPluginLoadContext? context = null;
        try
        {
            WriteAssembly(Path.Combine(directory, frameworkAssemblyName + ".dll"), frameworkAssemblyName, new Version(99, 9, 9, 9));
            File.WriteAllBytes(Path.Combine(directory, "demo.dll"), [1, 2, 3]);
            SeedSharedContract("host-contract", frameworkAssemblyName, directory);
            context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "demo.dll"));

            var assembly = context.LoadFromAssemblyName(new AssemblyName(frameworkAssemblyName));

            await Assert.That(AssemblyLoadContext.GetLoadContext(assembly)).IsEqualTo(AssemblyLoadContext.Default);
            await Assert.That(FurionPluginLoadContext.IsSharedFrameworkAssemblyPath(assembly.Location)).IsTrue();
            await Assert.That(assembly.GetName().Version).IsNotEqualTo(new Version(99, 9, 9, 9));
            await Assert.That(AssemblyLoadContext.Default.Assemblies.Any(candidate =>
                string.Equals(candidate.GetName().Name, frameworkAssemblyName, StringComparison.Ordinal)
                && string.IsNullOrEmpty(candidate.Location))).IsFalse();
        }
        finally
        {
            FurionSharedContracts.Remove("host-contract");
            context?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 绕过清单校验直接登记共享契约名
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="name">契约程序集简单名</param>
    /// <param name="directory">契约目录</param>
    private static void SeedSharedContract(string pluginId, string name, string directory)
    {
        var buckets = (ConcurrentDictionary<string, FurionContractBucket>)typeof(FurionSharedContracts)
            .GetField("s_buckets", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        buckets[pluginId] = new FurionContractBucket(FrozenSet.ToFrozenSet([name]), directory);
        typeof(FurionSharedContracts).GetMethod("RebuildCore", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
    }

    /// <summary>
    /// 按指定程序集名与版本落盘一个自定义程序集
    /// </summary>
    /// <param name="path">输出文件路径</param>
    /// <param name="name">程序集简单名</param>
    /// <param name="version">程序集版本</param>
    private static void WriteAssembly(string path, string name, Version version)
    {
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name) { Version = version }, typeof(object).Assembly);
        var module = builder.DefineDynamicModule(name);
        module.DefineType(name + ".HostCopy", TypeAttributes.Public | TypeAttributes.Class).CreateType();
        using var stream = File.Create(path);
        builder.Save(stream);
    }

    /// <summary>
    /// 按当前平台生成插件原生库文件名
    /// </summary>
    /// <param name="logicalName">不带前后缀的逻辑库名</param>
    /// <returns>当前平台原生库文件名</returns>
    private static string NativeLibraryFileName(string logicalName) =>
        OperatingSystem.IsWindows()
            ? logicalName + ".dll"
            : OperatingSystem.IsMacOS()
                ? "lib" + logicalName + ".dylib"
                : "lib" + logicalName + ".so";

    /// <summary>
    /// 定位运行时自带且当前平台可装载的原生库
    /// </summary>
    /// <returns>原生库完整路径</returns>
    private static string LocateRealNativeLibrary()
    {
        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        if (OperatingSystem.IsWindows())
        {
            var clrJit = Path.Combine(runtimeDirectory, "clrjit.dll");
            return File.Exists(clrJit)
                ? clrJit
                : Path.Combine(Environment.SystemDirectory, "kernel32.dll");
        }

        var fileName = OperatingSystem.IsMacOS() ? "libSystem.Native.dylib" : "libSystem.Native.so";
        return Path.Combine(runtimeDirectory, fileName);
    }
}
