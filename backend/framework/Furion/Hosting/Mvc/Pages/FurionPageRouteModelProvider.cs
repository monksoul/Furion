// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;
using Microsoft.AspNetCore.Razor.Hosting;

namespace Furion.Hosting.Mvc.Pages;

/// <summary>
/// 重建插件页面路由模型的提供器
/// </summary>
/// <remarks>
/// 页面地址按插件挂载槽位挂到插件公开地址下，根槽直接挂宿主根。
/// 不同插件的同名页面互不影响。
/// </remarks>
internal sealed class FurionPageRouteModelProvider : IPageRouteModelProvider
{
    /// <summary>
    /// 提供器次序
    /// </summary>
    /// <remarks>
    /// 排在原生页面路由模型提供器之后。
    /// </remarks>
    private const int ProviderOrder = -950;

    /// <summary>
    /// 原生 Razor 页面编译项种类
    /// </summary>
    private const string RazorPageDocumentKind = "mvc.1.0.razor-page";

    /// <summary>
    /// 页面路由模板元数据键
    /// </summary>
    private const string RouteTemplateKey = "RouteTemplate";

    /// <summary>
    /// 页面扩展名
    /// </summary>
    private static readonly string s_pageExtension = RazorViewEngine.ViewExtension;

    /// <summary>
    /// 页面路由值键
    /// </summary>
    private const string PageRouteValueKey = "page";

    /// <summary>
    /// 区域路由值键
    /// </summary>
    private const string AreaRouteValueKey = "area";

    /// <summary>
    /// 区域页面根目录段
    /// </summary>
    private const string AreaRootSegment = "/Areas/";

    /// <summary>
    /// 区域页面 <c>Pages</c> 目录段
    /// </summary>
    private const string AreaPagesSegment = "/Pages/";

    /// <summary>
    /// 应用部件管理器
    /// </summary>
    private readonly ApplicationPartManager _partManager;

    /// <summary>
    /// 插件归属解析
    /// </summary>
    private readonly IFurionControllerPluginProvider _pluginProvider;

    /// <summary>
    /// 初始化插件页面路由模型提供器
    /// </summary>
    /// <param name="partManager">应用部件管理器</param>
    /// <param name="pluginProvider">插件归属解析</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionPageRouteModelProvider(ApplicationPartManager partManager, IFurionControllerPluginProvider pluginProvider)
    {
        ArgumentNullException.ThrowIfNull(partManager);
        ArgumentNullException.ThrowIfNull(pluginProvider);
        _partManager = partManager;
        _pluginProvider = pluginProvider;
    }

    /// <inheritdoc />
    public int Order => ProviderOrder;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void OnProvidersExecuting(PageRouteModelProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var feature = new ViewsFeature();
        _partManager.PopulateFeature(feature);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var descriptor in feature.ViewDescriptors)
        {
            if (descriptor.Item is null
                || !string.Equals(descriptor.Item.Kind, RazorPageDocumentKind, StringComparison.Ordinal)
                || !visited.Add(descriptor.RelativePath))
            {
                continue;
            }

            var routeModel = CreateRouteModel(descriptor);
            if (routeModel is not null)
            {
                context.RouteModels.Add(routeModel);
            }
        }
    }

    /// <inheritdoc />
    public void OnProvidersExecuted(PageRouteModelProviderContext context)
    {
    }

    /// <summary>
    /// 按页面编译项构造插件页面路由模型
    /// </summary>
    /// <param name="descriptor">页面编译视图描述符</param>
    /// <returns>插件页面路由模型，非插件页面时为空</returns>
    private PageRouteModel? CreateRouteModel(CompiledViewDescriptor descriptor)
    {
        var item = descriptor.Item!;
        var assembly = item.Type.Assembly;
        if (!_pluginProvider.TryGetPluginId(assembly, out var pluginId) || string.IsNullOrWhiteSpace(pluginId))
        {
            return null;
        }

        var pluginRoot = FurionDefaults.PluginViewRoot + "/" + pluginId;
        var relativePath = descriptor.RelativePath;
        string? areaName = null;
        string viewEnginePath;
        string pageRoute;
        if (relativePath.StartsWith(pluginRoot + AreaRootSegment, StringComparison.OrdinalIgnoreCase))
        {
            if (!TryParseAreaPath(relativePath, pluginRoot, out areaName, out viewEnginePath))
            {
                return null;
            }

            pageRoute = "/" + areaName + viewEnginePath;
        }
        else if (relativePath.StartsWith(pluginRoot + AreaPagesSegment, StringComparison.OrdinalIgnoreCase))
        {
            viewEnginePath = ToViewEnginePath(relativePath[(pluginRoot + AreaPagesSegment).Length..]);
            pageRoute = viewEnginePath;
        }
        else
        {
            return null;
        }

        var routeTemplate = GetRouteTemplate(item);
        var mount = _pluginProvider.TryGetPluginMount(assembly, out var resolvedMount) ? resolvedMount : FurionPluginMountSlot.Plugin;
        _pluginProvider.TryGetPluginRoutePrefix(assembly, out var routePrefix);
        var prefixTemplate = BuildPrefixTemplate(pluginId!, mount, routePrefix);

        var routeModel = areaName is null
            ? new PageRouteModel(relativePath, viewEnginePath)
            : new PageRouteModel(relativePath, viewEnginePath, areaName);
        routeModel.RouteValues[PageRouteValueKey] = viewEnginePath;
        routeModel.RouteValues[FurionDefaults.PluginRouteValueName] = pluginId!;
        if (areaName is not null)
        {
            routeModel.RouteValues[AreaRouteValueKey] = areaName;
        }

        PopulateSelectors(routeModel, relativePath, pageRoute, routeTemplate, prefixTemplate);
        return routeModel;
    }

    /// <summary>
    /// 解析区域页面相对路径
    /// </summary>
    /// <param name="relativePath">带插件根的页面相对路径</param>
    /// <param name="pluginRoot">插件视图根</param>
    /// <param name="areaName">区域名，解析失败时为空</param>
    /// <param name="viewEnginePath">页面视图引擎路径，解析失败时为空</param>
    /// <returns>解析成功返回真</returns>
    private static bool TryParseAreaPath(string relativePath, string pluginRoot, out string? areaName, out string viewEnginePath)
    {
        areaName = null;
        viewEnginePath = string.Empty;
        var areaStart = pluginRoot.Length + AreaRootSegment.Length;
        var areaEnd = relativePath.IndexOf('/', areaStart);
        if (areaEnd <= areaStart)
        {
            return false;
        }

        if (!relativePath.AsSpan(areaEnd).StartsWith(AreaPagesSegment, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        areaName = relativePath[areaStart..areaEnd];
        viewEnginePath = ToViewEnginePath(relativePath[(areaEnd + AreaPagesSegment.Length)..]);
        return true;
    }

    /// <summary>
    /// 把页面文件名相对路径转为视图引擎路径
    /// </summary>
    /// <param name="path">去掉页面根与页目录后的相对路径</param>
    /// <returns>以斜杠起头的视图引擎路径</returns>
    private static string ToViewEnginePath(string path) =>
        "/" + path[..^s_pageExtension.Length];

    /// <summary>
    /// 按挂载槽位构出插件公开前缀模板
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="mount">挂载槽位</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>以斜杠起头的前缀模板，根槽为空串</returns>
    private static string BuildPrefixTemplate(string pluginId, FurionPluginMountSlot mount, string routePrefix)
    {
        var prefixBody = mount.GetPrefixBody(pluginId, routePrefix);
        return prefixBody.Length == 0 ? string.Empty : "/" + prefixBody;
    }

    /// <summary>
    /// 读取页面自定义路由模板
    /// </summary>
    /// <param name="item">页面编译项</param>
    /// <returns>自定义路由模板，未声明时为空</returns>
    private static string? GetRouteTemplate(RazorCompiledItem item) => item.Metadata
        .OfType<RazorCompiledItemMetadataAttribute>()
        .FirstOrDefault(static attribute => string.Equals(attribute.Key, RouteTemplateKey, StringComparison.Ordinal))
        ?.Value;

    /// <summary>
    /// 填充页面选择器
    /// </summary>
    /// <remarks>
    /// Index 页面另加父目录路由，页面自身路由不参与链接生成。
    /// </remarks>
    /// <param name="routeModel">页面路由模型</param>
    /// <param name="relativePath">页面相对路径</param>
    /// <param name="pageRoute">页面自身路由，如 /Index 或 /Blog/Index</param>
    /// <param name="routeTemplate">页面自定义路由模板，未声明时为空</param>
    /// <param name="prefixTemplate">插件公开前缀模板，根槽为空串</param>
    private static void PopulateSelectors(PageRouteModel routeModel, string relativePath, string pageRoute, string? routeTemplate, string prefixTemplate)
    {
        var selectorModel = CreateSelectorModel(pageRoute, routeTemplate, prefixTemplate);
        routeModel.Selectors.Add(selectorModel);

        var fileName = Path.GetFileName(relativePath);
        if (!AttributeRouteModel.IsOverridePattern(routeTemplate) && string.Equals("Index" + s_pageExtension, fileName, StringComparison.OrdinalIgnoreCase))
        {
            selectorModel.AttributeRouteModel!.SuppressLinkGeneration = true;
            var index = pageRoute.LastIndexOf('/');
            var parentDirectoryPath = index == -1 ? string.Empty : pageRoute[..index];
            routeModel.Selectors.Add(CreateSelectorModel(parentDirectoryPath, routeTemplate, prefixTemplate));
        }
    }

    /// <summary>
    /// 构造单个页面选择器
    /// </summary>
    /// <param name="pageRoute">页面自身路由</param>
    /// <param name="routeTemplate">页面自定义路由模板，未声明时为空</param>
    /// <param name="prefixTemplate">插件公开前缀模板，根槽为空串</param>
    /// <returns>页面选择器</returns>
    private static SelectorModel CreateSelectorModel(string pageRoute, string? routeTemplate, string prefixTemplate)
    {
        var combined = AttributeRouteModel.CombineTemplates(pageRoute, routeTemplate);
        return new SelectorModel
        {
            AttributeRouteModel = new AttributeRouteModel { Template = PrefixTemplate(prefixTemplate, combined) },
            EndpointMetadata =
            {
                new PageRouteMetadata(pageRoute, routeTemplate)
            }
        };
    }

    /// <summary>
    /// 把插件公开前缀拼到页面路由之前
    /// </summary>
    /// <remarks>
    /// 页面自定义绝对模板同样挂到插件前缀下。
    /// </remarks>
    /// <param name="prefixTemplate">插件公开前缀模板，根槽为空串</param>
    /// <param name="pageTemplate">页面相对或绝对路由模板</param>
    /// <returns>带插件前缀的完整路由模板</returns>
    private static string? PrefixTemplate(string prefixTemplate, string? pageTemplate)
    {
        if (prefixTemplate.Length == 0)
        {
            return pageTemplate;
        }

        var body = pageTemplate?.TrimStart('/');
        return string.IsNullOrEmpty(body) ? prefixTemplate : prefixTemplate + "/" + body;
    }
}
