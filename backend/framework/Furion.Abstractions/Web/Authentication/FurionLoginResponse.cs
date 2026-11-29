// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 登录成功响应体
/// </summary>
/// <remarks>
/// 登录成功时由统一认证入口写给客户端。
/// JSON 字段名 <c>tokens</c>、<c>username</c>、<c>displayName</c> 与 <c>roles</c> 是前端契约，不得改名。
/// </remarks>
public sealed record FurionLoginResponse
{
    /// <summary>
    /// 初始化登录成功响应体
    /// </summary>
    /// <param name="tokens">访问令牌与刷新令牌</param>
    /// <param name="username">用户名</param>
    /// <param name="displayName">显示名</param>
    /// <param name="roles">角色名清单</param>
    /// <exception cref="ArgumentNullException">令牌对或角色名清单为空时抛出</exception>
    /// <exception cref="ArgumentException">用户名或显示名为空或只含空白时抛出</exception>
    public FurionLoginResponse(FurionTokenPair tokens, string username, string displayName, IReadOnlyList<string> roles)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(roles);
        Tokens = tokens;
        Username = username;
        DisplayName = displayName;
        Roles = roles;
    }

    /// <summary>
    /// 访问令牌与刷新令牌
    /// </summary>
    public FurionTokenPair Tokens { get; }

    /// <summary>
    /// 用户名
    /// </summary>
    public string Username { get; }

    /// <summary>
    /// 显示名
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// 角色名清单
    /// </summary>
    public IReadOnlyList<string> Roles { get; }
}
