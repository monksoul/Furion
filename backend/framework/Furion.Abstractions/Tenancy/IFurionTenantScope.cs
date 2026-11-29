// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 租户切换点
/// </summary>
/// <remarks>
/// 插件拿到的 <see cref="IFurionTenant"/> 只读，不能切换。
/// 替换租户实现时必须同时实现本接口，否则宿主启动失败。
/// </remarks>
public interface IFurionTenantScope : IFurionTenant
{
    /// <summary>
    /// 在当前作用域内切换租户
    /// </summary>
    /// <remarks>
    /// 切换随异步续体向下传播，可以嵌套。
    /// </remarks>
    /// <param name="tenant">目标租户，空表示临时清空为宿主域</param>
    /// <returns>切换作用域，释放后恢复切换前的租户</returns>
    IDisposable Change(FurionTenantIdentity? tenant);
}
