// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Frontend;

/// <summary>
/// 前端 HTML 脚本注入项
/// </summary>
/// <remarks>
/// 内容按原样插入声明了 frontend 的插件前端 HTML 页面。
/// 目标插件标识为空表示对所有插件前端生效。
/// 不处理进程型插件自服务的页面与插件 Razor 视图。
/// </remarks>
/// <param name="Content">要插入的 HTML 片段，通常为脚本标签</param>
/// <param name="Placement">插入位置，默认 Head</param>
/// <param name="TargetPluginId">目标插件标识，默认空表示全部插件</param>
/// <param name="Title">脚本标题，仅用于管理展示，默认空</param>
public sealed record FurionFrontendScript(
    string Content,
    FurionFrontendScriptPlacement Placement = FurionFrontendScriptPlacement.Head,
    string? TargetPluginId = null,
    string? Title = null);
