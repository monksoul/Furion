// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Web.Endpoints;

/// <summary>
/// 记录插件端点归属和权限的附加信息
/// </summary>
/// <remarks>
/// 声明式端点和运行期端点都会带上这条信息。
/// 鉴权和签名校验按这条信息决定放行还是拒绝。
/// </remarks>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Permission">所需权限标识，空表示不校验权限</param>
/// <param name="Anonymous">是否匿名开放，默认假</param>
/// <param name="InteropOnly">是否只接受通过签名校验的插件调用方，默认假</param>
/// <param name="InteropCallers">允许调用的插件标识清单，空表示不限定</param>
/// <param name="Mount">端点挂载位置，默认普通插件槽</param>
/// <param name="RoutePrefix">统一路由前缀，默认 /furion</param>
/// <param name="PrefixBody">前缀体，空表示按槽位与前缀现算</param>
internal sealed record FurionPluginEndpointMetadata(
    string PluginId,
    string? Permission = null,
    bool Anonymous = false,
    bool InteropOnly = false,
    IReadOnlyList<string>? InteropCallers = null,
    FurionPluginMountSlot Mount = FurionPluginMountSlot.Plugin,
    string RoutePrefix = FurionDefaults.RoutePrefix,
    string? PrefixBody = null)
{
    /// <summary>
    /// 是否要求已验证的插件调用方
    /// </summary>
    internal bool RequiresPluginCaller => InteropOnly || InteropCallers is { Count: > 0 };

    /// <summary>
    /// 插件作用域前缀体，不含前导斜杠
    /// </summary>
    /// <remarks>
    /// 未提供时按槽位与前缀现算。
    /// 根前端槽为空串，前端基路径不影响后端作用域。
    /// </remarks>
    /// <returns>作用域前缀体</returns>
    internal string ScopeRootBody()
    {
        return PrefixBody ?? Mount.GetPrefixBody(PluginId, RoutePrefix);
    }

    /// <summary>
    /// 按挂载槽位拼接插件作用域内的本地路径
    /// </summary>
    /// <remarks>
    /// 根前端槽与管理控制台槽无插件标识段。
    /// </remarks>
    /// <param name="path">去掉 ~/ 前缀后的本地路径</param>
    /// <returns>带作用域前缀的完整路径</returns>
    internal string ScopePath(string path)
    {
        return CombineScopePath(ScopeRootBody(), path);
    }

    /// <summary>
    /// 拼接前端静态资源作用域路径
    /// </summary>
    /// <remarks>
    /// 前端基路径只影响静态资源路径，不改变控制器与端点路由。
    /// </remarks>
    /// <param name="path">去掉 ~/ 前缀后的资源路径</param>
    /// <param name="frontendBasePath">前端静态资源子路径，可为空</param>
    /// <returns>带作用域与前端子路径的完整路径</returns>
    internal string ScopeAssetPath(string path, string? frontendBasePath)
    {
        var prefixBody = ScopeRootBody();
        var basePath = frontendBasePath?.Trim('/');
        if (Mount is FurionPluginMountSlot.Plugin && !string.IsNullOrEmpty(basePath))
        {
            prefixBody = string.IsNullOrEmpty(prefixBody) ? basePath : prefixBody + "/" + basePath;
        }

        return CombineScopePath(prefixBody, path);
    }

    /// <summary>
    /// 拼接前缀体与相对路径
    /// </summary>
    /// <param name="prefixBody">前缀体</param>
    /// <param name="path">相对路径</param>
    /// <returns>以斜杠开头的完整路径</returns>
    private static string CombineScopePath(string prefixBody, string path)
    {
        var trimmed = path.TrimStart('/');
        return string.IsNullOrEmpty(prefixBody) ? "/" + trimmed : "/" + prefixBody + "/" + trimmed;
    }
}
