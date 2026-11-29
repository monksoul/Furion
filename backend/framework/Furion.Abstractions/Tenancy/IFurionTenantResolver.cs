// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 租户解析器契约，从请求解析出租户
/// </summary>
/// <remarks>
/// 发布后只增不改。
/// 宿主在 <c>AddFurion</c> 之前注册自己的实现即可整体接管。
/// 默认实现只认用户声明、请求头与子域三个来源。
/// </remarks>
public interface IFurionTenantResolver
{
    /// <summary>
    /// 解析当前请求的租户
    /// </summary>
    /// <remarks>
    /// 返回的租户成为本次请求的当前租户。
    /// </remarks>
    /// <param name="context">本次解析的上下文，含请求与服务提供器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>解析出的租户，无租户时为空表示宿主域</returns>
    /// <exception cref="FurionTenantException">租户标识格式不合法时抛出</exception>
    ValueTask<FurionTenantIdentity?> ResolveAsync(FurionTenantResolveContext context, CancellationToken cancellationToken = default);
}
