// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using Furion.Plugins.Storage;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 原生库残留探针的测试
/// </summary>
/// <remarks>
/// 原生库按路径映射，装载上下文回收前不释放。
/// 探针按插件安装目录判定进程模块表里的映射。
/// </remarks>
public sealed class FurionNativeLibraryResidueProbeTests
{
    /// <summary>
    /// 验证插件安装目录里的原生库仍被映射时报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_MappedNativeLibrary_ReportsLeak(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var loadContext = new AssemblyLoadContext("native-library-probe", isCollectible: true);
        var handle = IntPtr.Zero;
        try
        {
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), new TestHelpers.FakeEnvironment(contentRoot));
            var installPath = storage.GetInstallPath("native-library-probe");
            Directory.CreateDirectory(installPath);
            var libraryPath = Path.Combine(installPath, NativeLibraryFileName("demo-native-mapped"));
            File.Copy(LocateRealNativeLibrary(), libraryPath);
            handle = NativeLibrary.Load(libraryPath);
            cancellationToken.ThrowIfCancellationRequested();

            var probe = new FurionNativeLibraryResidueProbe(storage);
            var leak = probe.Inspect("native-library-probe", new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.NativeLibraries);
            await Assert.That(leak.RetainedCount).IsNotNull();
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(0);
            await Assert.That(leak.Detail).Contains("demo-native-mapped");
        }
        finally
        {
            if (handle != IntPtr.Zero)
            {
                NativeLibrary.Free(handle);
            }

            loadContext.Unload();
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证安装目录里没有映射的原生库时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_NoMappedNativeLibrary_ReportsNoLeak(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var loadContext = new AssemblyLoadContext("native-library-clean", isCollectible: true);
        try
        {
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), new TestHelpers.FakeEnvironment(contentRoot));
            Directory.CreateDirectory(storage.GetInstallPath("native-library-clean"));
            cancellationToken.ThrowIfCancellationRequested();

            var probe = new FurionNativeLibraryResidueProbe(storage);
            var leak = probe.Inspect("native-library-clean", new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNull()
                .Because("No native library of the plugin is mapped, so there is no file lock to report.");
        }
        finally
        {
            loadContext.Unload();
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证装载上下文已回收时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_ReclaimedLoadContext_ReportsNoLeak(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        try
        {
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), new TestHelpers.FakeEnvironment(contentRoot));
            var installPath = storage.GetInstallPath("native-library-reclaimed");
            Directory.CreateDirectory(installPath);
            File.Copy(LocateRealNativeLibrary(), Path.Combine(installPath, NativeLibraryFileName("demo-native-reclaimed")));
            cancellationToken.ThrowIfCancellationRequested();

            var probe = new FurionNativeLibraryResidueProbe(storage);
            var leak = probe.Inspect("native-library-reclaimed", new WeakReference<AssemblyLoadContext>(new AssemblyLoadContext("reclaimed", isCollectible: true)));

            await Assert.That(leak).IsNull()
                .Because("The probe runs only while the load context is still alive.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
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
