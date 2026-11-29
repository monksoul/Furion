// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 当前租户请求特性
/// </summary>
/// <remarks>
/// 租户中间件解析成功后才存在。
/// 控制器、端点与中间件用 <see cref="FurionTenantExtensions.GetFurionTenant" /> 扩展读取。
/// </remarks>
public interface IFurionTenantFeature
{
    /// <summary>
    /// 当前租户
    /// </summary>
    /// <remarks>
    /// 无租户时本特性不存在。
    /// </remarks>
    FurionTenantIdentity Tenant { get; }
}
