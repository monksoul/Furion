// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 权限目录契约
/// </summary>
/// <remarks>
/// 目录汇总已激活插件声明的全部权限。
/// 只读，读取不改变任何插件状态。
/// 插件装卸或声明变化后，下一次读取即反映最新目录。
/// </remarks>
public interface IFurionPermissionCatalog
{
    /// <summary>
    /// 列出全部权限声明
    /// </summary>
    /// <returns>按完整权限码排序的权限声明清单</returns>
    IReadOnlyList<FurionPermissionDefinition> List();
}
