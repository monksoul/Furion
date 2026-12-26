// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查插件目录里的原生库是否仍被进程映射
/// </summary>
/// <remarks>
/// 只读读取进程模块表，不释放任何句柄。
/// 装载上下文回收后由框架释放原生库，本探针只报告仍被映射的库。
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
        if (!FurionNativeLibraryRelease.TryReadMappedModulePaths(installPath, out var modulePaths))
        {
            return FurionPluginResidueProbeOutcome.Incomplete("The process module list is not available on this platform.");
        }

        foreach (var modulePath in modulePaths)
        {
            mapped.Add(Path.GetFileName(modulePath));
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
            "Native libraries of this plugin are still mapped by the process. The framework releases them once the load context is reclaimed; a library that stays mapped is only released by a host restart, so avoid shipping native libraries when the plugin must be reloaded in place.",
            mapped.Count,
            string.Join("; ", details)));
    }
}
