// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查插件目录里的原生库是否仍被进程映射
/// </summary>
/// <remarks>
/// 只读读取进程模块表，不释放任何句柄。
/// 原生库按路径映射，装载上下文回收前不释放。
/// </remarks>
/// <param name="storage">插件文件存储</param>
internal sealed class FurionNativeLibraryResidueProbe(IFurionPluginStorage storage) : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.NativeLibraries;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
        => InspectOutcome(pluginId, unloadedContext).Leak;

    /// <inheritdoc />
    public FurionPluginResidueProbeOutcome InspectOutcome(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out _))
        {
            return FurionPluginResidueProbeOutcome.Clean;
        }

        string installPath;
        try
        {
            installPath = storage.GetInstallPath(pluginId);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return FurionPluginResidueProbeOutcome.Incomplete(
                $"The install directory of the plugin could not be resolved: {exception.GetType().Name}");
        }

        var mapped = new List<string>();
        try
        {
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule module in process.Modules)
            {
                string fileName;
                try
                {
                    fileName = module.FileName ?? string.Empty;
                }
                catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
                {
                    continue;
                }

                if (fileName.Length > 0 && IsInsideInstallPath(installPath, fileName))
                {
                    mapped.Add(Path.GetFileName(fileName));
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException
                                              or PlatformNotSupportedException)
        {
            return FurionPluginResidueProbeOutcome.Incomplete(
                $"The process module list is not available on this platform: {exception.GetType().Name}");
        }

        if (mapped.Count == 0)
        {
            return FurionPluginResidueProbeOutcome.Clean;
        }

        var details = new List<string>();
        foreach (var name in mapped.Take(5))
        {
            details.Add(name);
        }

        if (mapped.Count > 5)
        {
            details.Add($"{mapped.Count - 5} more native librar(y/ies)");
        }

        return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
            Source,
            "Native libraries of this plugin are still mapped by the process. A native library is released only when the load context is collected, so a host restart finishes the cleanup; avoid shipping native libraries when the plugin must be reloaded in place.",
            mapped.Count,
            string.Join("; ", details)));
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
