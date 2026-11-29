// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Endpoints;

namespace Furion.Plugins.Scope;

/// <summary>
/// 按插件标识读取插件清单与安装状态
/// </summary>
/// <remarks>
/// 每次读取都现查注册中心，不缓存。
/// </remarks>
internal sealed class FurionPluginIdentity : IFurionPluginIdentity
{
    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 初始化插件身份
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="registry">插件注册中心</param>
    /// <param name="routePrefix">统一路由前缀，默认 /furion</param>
    /// <exception cref="ArgumentNullException">插件标识为空或插件注册中心为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginIdentity(string pluginId, IFurionPluginRegistry registry, string routePrefix = FurionDefaults.RoutePrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(registry);
        PluginId = pluginId;
        _registry = registry;
        _routePrefix = routePrefix;
    }

    /// <inheritdoc />
    public string PluginId { get; }

    /// <inheritdoc />
    public FurionPluginMountSlot Mount => Manifest?.MountAt ?? FurionPluginMountSlot.Plugin;

    /// <inheritdoc />
    public string? BasePath => Manifest is { MountAt: FurionPluginMountSlot.Plugin } manifest ? manifest.Frontend?.BasePath : null;

    /// <inheritdoc />
    public string PublicPrefix
    {
        get
        {
            var body = Manifest is { } manifest
                ? manifest.GetPublicPrefixBody(_routePrefix)
                : Mount.GetPrefixBody(PluginId, _routePrefix);
            return string.IsNullOrEmpty(body) ? "/" : "/" + body;
        }
    }

    /// <inheritdoc />
    public string FrontendPrefix
    {
        get
        {
            var body = Manifest is { } manifest
                ? manifest.GetFrontendPrefixBody(_routePrefix)
                : Mount.GetPrefixBody(PluginId, _routePrefix);
            return string.IsNullOrEmpty(body) ? "/" : "/" + body;
        }
    }

    /// <inheritdoc />
    public bool IsInstalled => _registry.IsInstalled(PluginId);

    /// <inheritdoc />
    public FurionPluginManifest? Manifest => _registry.FindActive(PluginId)?.Manifest;
}
