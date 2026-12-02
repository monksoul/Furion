// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Scanning;

/// <summary>
/// 插件扫描能力契约
/// </summary>
/// <remarks>
/// 只读发现已激活插件与特性，不得改变其他插件的状态。
/// 结果不交出程序集、装载上下文或类型实例。
/// 类型名来自可回收装载上下文，插件卸载后不要长期持有。
/// </remarks>
public interface IFurionPluginTypeScanner
{
    /// <summary>
    /// 获取已激活插件的清单
    /// </summary>
    /// <remarks>
    /// 只含已激活的插件，不含已禁用或已卸载的插件。
    /// 每项只有插件标识、版本与程序集简名。
    /// </remarks>
    /// <returns>已激活插件快照清单</returns>
    IReadOnlyList<FurionActivePluginSnapshot> GetActivePluginAssemblies();

    /// <summary>
    /// 发现插件内实现指定契约的具体类型
    /// </summary>
    /// <remarks>
    /// 契约可为开放泛型。
    /// 只返回类型全名，不给出类型实例。
    /// </remarks>
    /// <param name="request">类型发现请求</param>
    /// <returns>具体类型全名清单</returns>
    /// <exception cref="ArgumentNullException">请求、插件标识或契约类型为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    IReadOnlyList<string> ScanTypes(FurionPluginTypeScanRequest request);

    /// <summary>
    /// 发现插件内带指定特性的具体类型
    /// </summary>
    /// <remarks>
    /// 类型自身与类型声明的方法都参与扫描，抽象类型跳过。
    /// </remarks>
    /// <param name="request">特性发现请求</param>
    /// <returns>发现结果清单</returns>
    /// <exception cref="ArgumentNullException">请求、插件标识或特性类型为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白，或特性类型不是 <see cref="Attribute"/> 派生时抛出</exception>
    IReadOnlyList<FurionPluginAttributedType> ScanAttributedTypes(FurionPluginAttributeScanRequest request);
}
