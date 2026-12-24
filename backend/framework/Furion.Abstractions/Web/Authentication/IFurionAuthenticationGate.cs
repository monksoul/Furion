// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Claims;

namespace Furion.Web.Authentication;

/// <summary>
/// 插件端点认证守门契约
/// </summary>
/// <remarks>
/// 由身份域权威插件实现，一个插件一份。
/// 大脑按令牌签发方解析对应域的权威，只验本域的令牌与本域的权限。
/// 用户身份用原生 <see cref="ClaimsPrincipal" /> 表达，不要返回自定义用户模型。
/// </remarks>
public interface IFurionAuthenticationGate
{
    /// <summary>
    /// 校验访问令牌
    /// </summary>
    /// <param name="token">Bearer 令牌原文，已去掉方案前缀</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>校验通过返回原生主体，否则为空</returns>
    Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>
    /// 判定主体是否具备所需权限
    /// </summary>
    /// <remarks>
    /// 权限标识为大脑拼好的完整权限码。
    /// </remarks>
    /// <param name="principal">认证通过的主体</param>
    /// <param name="permission">所需权限标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>具备权限返回真，否则返回假</returns>
    Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default);
}
