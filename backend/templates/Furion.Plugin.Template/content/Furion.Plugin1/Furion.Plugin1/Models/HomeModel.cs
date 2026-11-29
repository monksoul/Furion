// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugin1.Models;

/// <summary>
/// 首页模型
/// </summary>
public sealed class HomeModel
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
