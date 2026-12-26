// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件安装目录里的原生库映射读取与释放
/// </summary>
/// <remarks>
/// 调用方必须先确认插件装载上下文已回收，否则仍在使用的原生库被卸载会让进程崩溃。
/// 非 Windows 平台删除已映射文件不受限制，释放直接返回空清单。
/// </remarks>
internal static class FurionNativeLibraryRelease
{
    /// <summary>
    /// 单个原生库的最大释放次数，64
    /// </summary>
    private const int MaxReleaseAttempts = 64;

    /// <summary>
    /// 列出安装目录内仍被进程映射的原生库路径
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="modulePaths">去重后的模块路径清单</param>
    /// <returns>进程模块表可读时返回真</returns>
    /// <exception cref="ArgumentException">安装目录为空或只含空白时抛出</exception>
    internal static bool TryReadMappedModulePaths(string installPath, out IReadOnlyList<string> modulePaths)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        if (!TryReadModuleFileNames(out var fileNames))
        {
            modulePaths = [];
            return false;
        }

        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fileName in fileNames)
        {
            if (fileName.Length > 0 && IsInsideInstallPath(installPath, fileName) && seen.Add(fileName))
            {
                paths.Add(fileName);
            }
        }

        modulePaths = paths;
        return true;
    }

    /// <summary>
    /// 释放安装目录内仍被进程映射的原生库
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <returns>已释放的原生库数与释放后仍被映射的原生库文件名</returns>
    /// <exception cref="ArgumentException">安装目录为空或只含空白时抛出</exception>
    internal static (int Released, IReadOnlyList<string> Remaining) Release(string installPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        if (!OperatingSystem.IsWindows() || !TryReadMappedModulePaths(installPath, out var modulePaths))
        {
            return (0, []);
        }

        var released = 0;
        var remaining = new List<string>();
        foreach (var modulePath in modulePaths)
        {
            ReleaseModule(modulePath);
            if (IsMapped(modulePath))
            {
                remaining.Add(Path.GetFileName(modulePath));
            }
            else
            {
                released++;
            }
        }

        return (released, remaining);
    }

    /// <summary>
    /// 把一个原生库的装载计数降到零
    /// </summary>
    /// <remarks>
    /// 模块仍在进程模块表里才继续释放，卸载后立即停止。
    /// </remarks>
    /// <param name="modulePath">原生库完整路径</param>
    private static void ReleaseModule(string modulePath)
    {
        try
        {
            var handle = NativeLibrary.Load(modulePath);
            var attempts = 0;
            while (attempts < MaxReleaseAttempts && IsMapped(modulePath))
            {
                NativeLibrary.Free(handle);
                attempts++;
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException
                                              or InvalidOperationException or ArgumentException)
        {
        }
    }

    /// <summary>
    /// 判断原生库是否仍在进程模块表里
    /// </summary>
    /// <param name="modulePath">原生库完整路径</param>
    /// <returns>仍在模块表里返回真</returns>
    private static bool IsMapped(string modulePath)
    {
        if (!TryReadModuleFileNames(out var fileNames))
        {
            return false;
        }

        foreach (var fileName in fileNames)
        {
            if (string.Equals(fileName, modulePath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 读取当前进程已映射模块的完整路径
    /// </summary>
    /// <param name="fileNames">模块路径清单</param>
    /// <returns>进程模块表可读时返回真</returns>
    private static bool TryReadModuleFileNames(out IReadOnlyList<string> fileNames)
    {
        var names = new List<string>();
        try
        {
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule module in process.Modules)
            {
                try
                {
                    if (module.FileName is { Length: > 0 } fileName)
                    {
                        names.Add(fileName);
                    }
                }
                catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
                {
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException
                                              or PlatformNotSupportedException)
        {
            fileNames = [];
            return false;
        }

        fileNames = names;
        return true;
    }

    /// <summary>
    /// 判断模块路径是否落在插件安装目录内
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="modulePath">模块文件路径</param>
    /// <returns>落在安装目录内时返回真</returns>
    private static bool IsInsideInstallPath(string installPath, string modulePath)
    {
        try
        {
            return FurionPluginPaths.IsWithin(installPath, modulePath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
