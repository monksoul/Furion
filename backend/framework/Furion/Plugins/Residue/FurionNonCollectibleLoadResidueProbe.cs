// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查插件程序集是否被装载到不可回收上下文
/// </summary>
/// <remarks>
/// 只读发现，不改写运行时表。
/// <c>Assembly.LoadFile</c>、<c>Assembly.LoadFrom</c> 与默认上下文装载都留下不可回收副本。
/// 宿主侧清缓存释放不了这份副本，插件侧改装载方式后新副本才可回收。
/// </remarks>
internal sealed class FurionNonCollectibleLoadResidueProbe : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.NonCollectibleLoads;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out var loadContext))
        {
            return null;
        }

        var findings = FurionPluginNonCollectibleLoadScan.Find(loadContext);
        if (findings.Count == 0)
        {
            return null;
        }

        var details = new List<string>();
        foreach (var finding in findings)
        {
            details.Add(finding.Kind switch
            {
                FurionPluginNonCollectibleLoadScan.LoadFileKind =>
                    $"{finding.Kind}: {finding.AssemblyName} was loaded by Assembly.LoadFile from {finding.Location}",
                FurionPluginNonCollectibleLoadScan.NonCollectibleCopyKind =>
                    $"{finding.Kind}: {finding.AssemblyName} also lives in context '{finding.ContextName}' loaded from {finding.Location}",
                _ => $"{finding.Kind}: the plugin load context is not collectible, so it can never be unloaded"
            });
        }

        return new FurionPluginResidueLeak(
            Source,
            "An assembly of this plugin was also loaded outside the plugin load context. That copy lives in a non-collectible context and is never unloaded; load plugin assemblies through the plugin load context instead of Assembly.LoadFile, Assembly.LoadFrom or the default context.",
            findings.Count,
            string.Join("; ", details));
    }
}
