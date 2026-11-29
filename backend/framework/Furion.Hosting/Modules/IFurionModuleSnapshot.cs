// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块装配快照契约
/// </summary>
/// <remarks>
/// 启动后不再变化。
/// 返回的记录不引用类型或程序集。
/// </remarks>
public interface IFurionModuleSnapshot
{
    /// <summary>
    /// 获取装配顺序记录
    /// </summary>
    /// <returns>实际装配顺序</returns>
    IReadOnlyList<FurionModuleStep> GetModules();

    /// <summary>
    /// 获取服务注册记录
    /// </summary>
    /// <returns>全部服务注册记录</returns>
    IReadOnlyList<FurionServiceRegistration> GetServices();
}
