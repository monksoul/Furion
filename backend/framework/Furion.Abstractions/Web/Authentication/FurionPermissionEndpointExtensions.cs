// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 最小 API 的权限声明扩展
/// </summary>
/// <remarks>
/// 一行声明端点所需权限，并附加 Furion 授权策略。
/// 权限写业务短码，完整码按插件标识自动补齐。
/// 显式 <c>AllowAnonymous</c> 优先。
/// </remarks>
public static class FurionPermissionEndpointExtensions
{
    /// <summary>
    /// 要求调用方持有指定权限
    /// </summary>
    /// <param name="builder">端点构建器</param>
    /// <param name="permission">权限业务短码</param>
    /// <param name="displayName">人类可读名称，默认空表示按权限标识自动生成</param>
    /// <returns>原端点构建器，支持链式调用</returns>
    /// <exception cref="ArgumentNullException">端点构建器为空时抛出</exception>
    /// <exception cref="ArgumentException">权限短码为空或只含空白时抛出</exception>
    public static IEndpointConventionBuilder RequireFurionPermission(this IEndpointConventionBuilder builder, string permission, string? displayName = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .WithMetadata(new FurionPermissionAttribute(permission, displayName))
            .RequireAuthorization(FurionDefaults.FurionPolicyName);
    }
}
