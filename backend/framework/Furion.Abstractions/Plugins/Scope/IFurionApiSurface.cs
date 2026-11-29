// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace Furion.Plugins.Scope;

/// <summary>
/// 本插件与应用接口面的只读视图
/// </summary>
/// <remarks>
/// <see cref="Own"/> 只含本插件接口，<see cref="Application"/> 含应用全部接口。
/// 插件没有公开前缀时 <see cref="Own"/> 含全部接口。
/// 插件容器默认注入 <see cref="Own"/>，要全应用时改用 <see cref="Application"/>。
/// </remarks>
public interface IFurionApiSurface
{
    /// <summary>
    /// 本插件接口描述的提供程序
    /// </summary>
    IApiDescriptionGroupCollectionProvider Own { get; }

    /// <summary>
    /// 整个应用接口描述的提供程序
    /// </summary>
    /// <remarks>
    /// 包含其他插件贡献的描述。
    /// 插件自己的接口面用 <see cref="Own"/>。
    /// </remarks>
    IApiDescriptionGroupCollectionProvider Application { get; }
}
