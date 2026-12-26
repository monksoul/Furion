// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 原生库释放的测试
/// </summary>
/// <remarks>
/// 释放只覆盖插件安装目录内的模块，目录外的模块不受影响。
/// </remarks>
public sealed class FurionNativeLibraryReleaseTests
{
    /// <summary>
    /// 验证安装目录里映射的原生库被释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Release_MappedLibraryInInstallPath_ReleasesModule(CancellationToken cancellationToken)
    {
        var installPath = TestHelpers.CreateTempDirectory();
        var handle = IntPtr.Zero;
        try
        {
            var libraryPath = Path.Combine(installPath, NativeLibraryFileName("demo-native-release"));
            File.Copy(LocateRealNativeLibrary(), libraryPath);
            handle = NativeLibrary.Load(libraryPath);
            cancellationToken.ThrowIfCancellationRequested();

            var (released, remaining) = FurionNativeLibraryRelease.Release(installPath);

            await Assert.That(remaining).IsEmpty()
                .Because("the mapped native library of the install directory must be released.");
            if (OperatingSystem.IsWindows())
            {
                await Assert.That(released).IsGreaterThan(0);
                File.Delete(libraryPath);
                await Assert.That(File.Exists(libraryPath)).IsFalse()
                    .Because("a released native library no longer locks its file on Windows.");
            }
        }
        finally
        {
            if (handle != IntPtr.Zero && !OperatingSystem.IsWindows())
            {
                NativeLibrary.Free(handle);
            }

            TestHelpers.TryDeleteDirectory(installPath);
        }
    }

    /// <summary>
    /// 验证安装目录里没有映射的原生库时不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Release_InstallPathWithoutMappedLibrary_ReportsNothing(CancellationToken cancellationToken)
    {
        var installPath = TestHelpers.CreateTempDirectory();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var (released, remaining) = FurionNativeLibraryRelease.Release(installPath);

            await Assert.That(remaining).IsEmpty();
            await Assert.That(released).IsEqualTo(0);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(installPath);
        }
    }

    /// <summary>
    /// 验证安装目录为空白时抛出参数异常
    /// </summary>
    [Test]
    public async Task Release_BlankInstallPath_ThrowsArgumentException()
    {
        await Assert.That(() => FurionNativeLibraryRelease.Release(" ")).Throws<ArgumentException>();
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
