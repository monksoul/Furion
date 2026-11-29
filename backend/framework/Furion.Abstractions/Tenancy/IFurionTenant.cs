// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 租户与隔离上下文能力契约
/// </summary>
/// <remarks>
/// 租户是与插件相互独立的一层隔离。
/// 租户值随请求作用域，并沿异步续体向下传播。
/// 没有租户时按宿主域处理，本契约只读，不能切换租户。
/// </remarks>
public interface IFurionTenant
{
    /// <summary>
    /// 当前租户
    /// </summary>
    /// <remarks>
    /// 没有租户时为空。
    /// </remarks>
    FurionTenantIdentity? Current { get; }

    /// <summary>
    /// 当前租户标识
    /// </summary>
    /// <remarks>
    /// 没有租户时为空。
    /// </remarks>
    string? TenantId { get; }

    /// <summary>
    /// 当前租户的键前缀
    /// </summary>
    /// <remarks>
    /// 有租户时形如 <c>{tenantId}@</c>，没有租户时为空。
    /// </remarks>
    string? KeyPrefix { get; }

    /// <summary>
    /// 把点分资源名限定到当前租户
    /// </summary>
    /// <remarks>
    /// 租户级键隔离的唯一入口，结果形如 <c>{tenantId}@{key}</c>。
    /// </remarks>
    /// <param name="key">资源名，如缓存键、会话键、设置键与数据库命名空间</param>
    /// <returns>限定后的资源名，没有租户时原样返回</returns>
    /// <exception cref="ArgumentNullException">资源名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">资源名为空或只含空白时抛出</exception>
    string QualifyKey(string key);

    /// <summary>
    /// 把资源路径限定到当前租户
    /// </summary>
    /// <remarks>
    /// 租户级路径隔离的唯一入口，结果形如 <c>{tenantId}/{path}</c>。
    /// </remarks>
    /// <param name="path">资源路径，如存储键与数据目录相对路径</param>
    /// <returns>限定后的资源路径，没有租户时原样返回</returns>
    /// <exception cref="ArgumentNullException">资源路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">资源路径为空或不是合法相对路径时抛出</exception>
    string QualifyPath(string path);
}
