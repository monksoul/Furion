// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 当前请求的租户特性
/// </summary>
/// <remarks>
/// 没有租户时本特性不存在。
/// </remarks>
/// <param name="tenant">当前租户</param>
internal sealed class FurionTenantFeature(FurionTenantIdentity tenant) : IFurionTenantFeature
{
    /// <inheritdoc />
    public FurionTenantIdentity Tenant { get; } = tenant;
}
