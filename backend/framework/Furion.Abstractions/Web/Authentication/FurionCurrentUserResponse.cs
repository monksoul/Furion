// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 当前登录用户响应体
/// </summary>
/// <remarks>
/// 当前用户端点认证通过后返回本响应，未认证时返回 401。
/// 值取自原生 <see cref="System.Security.Claims.ClaimsPrincipal" /> 的声明，缺声明时对应项为空。
/// </remarks>
public sealed record FurionCurrentUserResponse
{
    /// <summary>
    /// 初始化当前登录用户响应体
    /// </summary>
    /// <param name="id">用户标识，无声明时为空</param>
    /// <param name="username">用户名，无声明时为空</param>
    /// <param name="displayName">显示名，无声明时为空</param>
    /// <param name="email">邮箱，无声明时为空</param>
    /// <param name="roles">角色名清单</param>
    /// <exception cref="ArgumentNullException">角色名清单为空时抛出</exception>
    public FurionCurrentUserResponse(string? id, string? username, string? displayName, string? email, IReadOnlyList<string> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        Id = id;
        Username = username;
        DisplayName = displayName;
        Email = email;
        Roles = roles;
    }

    /// <summary>
    /// 用户标识，无声明时为空
    /// </summary>
    public string? Id { get; init; }

    /// <summary>
    /// 用户名，无声明时为空
    /// </summary>
    public string? Username { get; init; }

    /// <summary>
    /// 显示名，无声明时为空
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// 邮箱，无声明时为空
    /// </summary>
    public string? Email { get; init; }

    /// <summary>
    /// 角色名清单
    /// </summary>
    public IReadOnlyList<string> Roles { get; init; }

    /// <summary>
    /// 是否必须先修改口令
    /// </summary>
    public bool MustChangePassword { get; init; }
}
