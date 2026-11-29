// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.ViewsPlugin2.Models;

/// <summary>
/// 视图页面使用的数据模型
/// </summary>
/// <remarks>
/// 只放标题和正文两个字段，交给视图显示。
/// </remarks>
public sealed class PageModel
{
    /// <summary>
    /// 标题
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// 正文
    /// </summary>
    public string? Message { get; init; }
}
