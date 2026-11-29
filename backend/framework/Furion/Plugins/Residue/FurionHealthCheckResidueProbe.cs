// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查健康检查注册表是否还持有被卸载插件
/// </summary>
/// <remarks>
/// 只读检查，不修改任何登记。
/// </remarks>
/// <param name="healthChecks">健康检查注册表</param>
internal sealed class FurionHealthCheckResidueProbe(FurionPluginHealthCheckRegistry healthChecks) : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.HealthChecks;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        var belongsTo = FurionPluginResidueAttribution.BelongsTo(unloadedContext);
        var count = healthChecks.Snapshot(pluginId).Count(entry => belongsTo is null || belongsTo(entry.Check.GetType().Assembly));
        return count > 0
            ? new FurionPluginResidueLeak(Source, "Health checks are still registered. Register them through the plugin so the runtime removes them on unload.", count)
            : null;
    }
}
