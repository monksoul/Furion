// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 最小 API 的域声明扩展
/// </summary>
/// <remarks>
/// 声明端点接受的令牌所属域，并附加 Furion 授权策略。
/// </remarks>
public static class FurionRealmEndpointExtensions
{
    /// <summary>
    /// 声明端点接受的令牌所属域
    /// </summary>
    /// <param name="builder">端点构建器</param>
    /// <param name="realms">接受的域标识，可为 <c>host</c>、<c>self</c>、<c>*</c> 或插件标识</param>
    /// <returns>原端点构建器，支持链式调用</returns>
    /// <exception cref="ArgumentNullException">端点构建器或域清单为 null 时抛出</exception>
    /// <exception cref="ArgumentException">域清单为空或只含空白项时抛出</exception>
    public static IEndpointConventionBuilder RequireFurionRealm(this IEndpointConventionBuilder builder, params string[] realms)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .WithMetadata(new FurionRealmAttribute(realms))
            .RequireAuthorization(FurionDefaults.FurionPolicyName);
    }
}
