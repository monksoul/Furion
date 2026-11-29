// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件可释放资源登记契约
/// </summary>
/// <remarks>
/// 只登记 DI 容器管不到、插件自己创建的对象。
/// 插件停用或卸载时框架会代为释放，单个释放失败不阻断其余释放。
/// 实现必须线程安全，允许并发登记与取消登记。
/// </remarks>
public interface IFurionPluginResourceLedger
{
    /// <summary>
    /// 登记生命周期随插件的可释放对象
    /// </summary>
    /// <remarks>
    /// 同一对象重复登记只保留一份，按引用匹配。
    /// 不可释放的对象直接忽略。
    /// 释放开始后登记可释放对象会抛出异常，对象仍归调用方释放。
    /// </remarks>
    /// <param name="resource">待登记对象，空或不可释放时忽略</param>
    /// <returns>登记成功返回真，空或不可释放返回假</returns>
    /// <exception cref="ObjectDisposedException">插件资源登记处已开始或已完成释放时抛出</exception>
    bool Register(object? resource);

    /// <summary>
    /// 取消登记，不释放对象
    /// </summary>
    /// <remarks>
    /// 调用后对象由调用方自己释放，插件停用或卸载时框架不再处理它。
    /// 按引用匹配，不按相等性匹配。
    /// </remarks>
    /// <param name="resource">要取消登记的对象</param>
    /// <returns>找到并移除返回真，否则返回假</returns>
    bool Unregister(object? resource);
}
