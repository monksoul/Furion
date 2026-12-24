// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc.Razor;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 为插件请求扩展视图查找位置
/// </summary>
/// <remarks>
/// 插件请求在 /Plugins/{插件标识}/ 下查找视图，页面请求先查 <c>Pages</c> 目录。
/// 插件根下找不到视图时回退宿主根的候选。
/// 宿主请求保持原生查找。
/// </remarks>
internal sealed class FurionPluginViewLocationExpander : IViewLocationExpander
{
    /// <summary>
    /// 扩展器值字典里的插件标识键
    /// </summary>
    private const string ViewLocationPluginIdKey = "Furion.PluginViewLocation.Id";

    /// <summary>
    /// 当前请求访问器
    /// </summary>
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 初始化插件视图位置扩展器
    /// </summary>
    /// <param name="httpContextAccessor">当前请求访问器</param>
    /// <exception cref="ArgumentNullException">请求访问器为空时抛出</exception>
    public FurionPluginViewLocationExpander(IHttpContextAccessor httpContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(httpContextAccessor);
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void PopulateValues(ViewLocationExpanderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var pluginId = _httpContextAccessor.HttpContext?.GetEndpoint()?.Metadata
            .GetMetadata<FurionPluginEndpointMetadata>()?.PluginId;
        context.Values[ViewLocationPluginIdKey] = pluginId ?? string.Empty;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文或视图位置集合为空时抛出</exception>
    public IEnumerable<string> ExpandViewLocations(ViewLocationExpanderContext context, IEnumerable<string> viewLocations)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(viewLocations);
        if (context.Values.TryGetValue(ViewLocationPluginIdKey, out var pluginId) && !string.IsNullOrEmpty(pluginId))
        {
            if (!string.IsNullOrEmpty(context.PageName))
            {
                yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Areas/{2}/Pages/{1}/{0}.cshtml";
                yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Areas/{2}/Pages/Shared/{0}.cshtml";
                yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Pages/{1}/{0}.cshtml";
                yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Pages/Shared/{0}.cshtml";
            }

            yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Areas/{2}/Views/{1}/{0}.cshtml";
            yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Areas/{2}/Views/Shared/{0}.cshtml";
            yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Views/{1}/{0}.cshtml";
            yield return FurionDefaults.PluginViewRoot + "/" + pluginId + "/Views/Shared/{0}.cshtml";
        }

        foreach (var location in viewLocations)
        {
            yield return location;
        }
    }
}
