// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Furion.Plugins.Scope;

/// <summary>
/// 按插件归属过滤应用接口描述的视图
/// </summary>
/// <remarks>
/// <see cref="Own" /> 只含本插件接口，<see cref="Application" /> 含应用全部接口。
/// 插件没有公开前缀时全部接口都算本插件的。
/// 端点按路径前缀归属，MVC 动作按控制器所在程序集归属。
/// </remarks>
/// <param name="publicPrefix">插件公开路径前缀</param>
/// <param name="pluginAssembly">插件程序集</param>
/// <param name="application">应用接口描述集合提供者</param>
internal sealed class FurionPluginApiSurface(string publicPrefix, Assembly pluginAssembly, IApiDescriptionGroupCollectionProvider application) : IFurionApiSurface, IApiDescriptionGroupCollectionProvider
{
    /// <inheritdoc />
    public IApiDescriptionGroupCollectionProvider Own => this;

    /// <inheritdoc />
    public IApiDescriptionGroupCollectionProvider Application => application;

    /// <summary>
    /// 过滤结果快照
    /// </summary>
    /// <remarks>
    /// 读取方一次读取即拿到同源的版本与集合。
    /// </remarks>
    private FilteredSnapshot? _filtered;

    /// <inheritdoc />
    public ApiDescriptionGroupCollection ApiDescriptionGroups
    {
        get
        {
            var source = application.ApiDescriptionGroups;
            if (Volatile.Read(ref _filtered) is { } cached && cached.Version == source.Version)
            {
                return cached.Collection;
            }

            var groups = new List<ApiDescriptionGroup>(source.Items.Count);
            foreach (var group in source.Items)
            {
                var owned = group.Items.Where(BelongsToPlugin).ToList();
                if (owned.Count > 0)
                {
                    groups.Add(new ApiDescriptionGroup(group.GroupName, owned));
                }
            }

            var filtered = new ApiDescriptionGroupCollection(groups, source.Version);
            Volatile.Write(ref _filtered, new FilteredSnapshot(source.Version, filtered));
            return filtered;
        }
    }

    /// <summary>
    /// 过滤结果与来源版本
    /// </summary>
    /// <param name="Version">应用接口面版本</param>
    /// <param name="Collection">按版本过滤后的接口集合</param>
    private sealed record FilteredSnapshot(int Version, ApiDescriptionGroupCollection Collection);

    /// <summary>
    /// 判断接口描述是否属于本插件
    /// </summary>
    /// <param name="description">接口描述</param>
    /// <returns>属于本插件时为真</returns>
    private bool BelongsToPlugin(ApiDescription description)
    {
        if (publicPrefix.Length == 0)
        {
            return true;
        }

        if (description.RelativePath is { Length: > 0 } relativePath
            && ("/" + relativePath.TrimStart('/')).StartsWith(publicPrefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return description.ActionDescriptor is ControllerActionDescriptor controller && ReferenceEquals(controller.ControllerTypeInfo.Assembly, pluginAssembly);
    }
}
