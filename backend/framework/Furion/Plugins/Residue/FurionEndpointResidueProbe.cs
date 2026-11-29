// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查端点数据源是否还持有被卸载插件
/// </summary>
/// <remarks>
/// 只读检查，不修改任何登记。
/// </remarks>
/// <param name="endpoints">插件端点数据源</param>
internal sealed class FurionEndpointResidueProbe(FurionPluginEndpointDataSource endpoints) : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.Endpoints;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        var count = endpoints.CountPlugin(pluginId, FurionPluginResidueAttribution.BelongsTo(unloadedContext));
        return count > 0
            ? new FurionPluginResidueLeak(Source, "Runtime endpoints are still registered. Map them in the module ConfigureApp so they are grouped and removed on unload.", count)
            : null;
    }
}
