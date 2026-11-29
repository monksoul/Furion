// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 令牌对
/// </summary>
/// <remarks>
/// 登录与续期都返回本对象。
/// 访问令牌做请求鉴权，刷新令牌做续期。
/// 构造时校验必填令牌，实例创建后不可改。
/// </remarks>
public sealed record FurionTokenPair
{
    /// <summary>
    /// 初始化令牌对
    /// </summary>
    /// <param name="accessToken">访问令牌</param>
    /// <param name="refreshToken">刷新令牌</param>
    /// <param name="accessTokenExpiresAtUtc">访问令牌到期时刻，世界协调时间</param>
    /// <param name="refreshTokenExpiresAtUtc">刷新令牌到期时刻，世界协调时间，默认空表示不公开</param>
    /// <exception cref="ArgumentException">访问令牌或刷新令牌为空或只含空白时抛出</exception>
    public FurionTokenPair(string accessToken, string refreshToken, DateTimeOffset accessTokenExpiresAtUtc, DateTimeOffset? refreshTokenExpiresAtUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        AccessToken = accessToken;
        RefreshToken = refreshToken;
        AccessTokenExpiresAtUtc = accessTokenExpiresAtUtc;
        RefreshTokenExpiresAtUtc = refreshTokenExpiresAtUtc;
    }

    /// <summary>
    /// 访问令牌
    /// </summary>
    public string AccessToken { get; }

    /// <summary>
    /// 刷新令牌
    /// </summary>
    public string RefreshToken { get; }

    /// <summary>
    /// 访问令牌到期时刻
    /// </summary>
    public DateTimeOffset AccessTokenExpiresAtUtc { get; }

    /// <summary>
    /// 刷新令牌到期时刻
    /// </summary>
    /// <remarks>
    /// 为空表示签发方不公开。
    /// </remarks>
    public DateTimeOffset? RefreshTokenExpiresAtUtc { get; }
}
