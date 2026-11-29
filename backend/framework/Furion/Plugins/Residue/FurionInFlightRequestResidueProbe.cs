// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查在途请求追踪器是否还持有被卸载插件
/// </summary>
/// <remarks>
/// 只读检查，不修改任何登记。
/// </remarks>
/// <param name="requests">在途请求追踪器</param>
internal sealed class FurionInFlightRequestResidueProbe(FurionPluginRequestTracker requests) : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.InFlightRequests;

    /// <inheritdoc />
    /// <remarks>
    /// 不区分新旧副本，按插件标识统计全部在途请求。
    /// </remarks>
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        var count = requests.Count(pluginId);
        return count > 0
            ? new FurionPluginResidueLeak(Source, "HTTP requests are still in flight. Long-running handlers must honor the request cancellation so unload can complete.", count)
            : null;
    }
}
