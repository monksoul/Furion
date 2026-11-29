// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Xml.XPath;

namespace Furion.Plugins.Documentation;

/// <summary>
/// 插件 XML 文档快照查询面
/// </summary>
/// <remarks>
/// 返回的文档是快照，插件装卸后不会自动更新。
/// 需要最新文档时再调用一次。
/// </remarks>
public interface IFurionPluginDocumentation
{
    /// <summary>
    /// 创建当前插件的合并 XML 文档快照
    /// </summary>
    /// <remarks>
    /// 插件未运行时返回空文档。
    /// </remarks>
    /// <returns>包含当前插件全部成员的文档快照</returns>
    XPathDocument CreateOwnDocumentSnapshot();

    /// <summary>
    /// 创建宿主与已启用插件的合并文档快照
    /// </summary>
    /// <returns>包含宿主与已启用插件全部成员的文档快照</returns>
    XPathDocument CreateApplicationDocumentSnapshot();
}
