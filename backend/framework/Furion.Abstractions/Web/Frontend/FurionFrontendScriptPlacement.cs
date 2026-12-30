// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Frontend;

/// <summary>
/// 前端脚本注入位置
/// </summary>
public enum FurionFrontendScriptPlacement
{
    /// <summary>
    /// 未指定或非法位置
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 插入 head 结束标签前
    /// </summary>
    Head = 1,

    /// <summary>
    /// 插入 body 结束标签前
    /// </summary>
    Body = 2,
}
