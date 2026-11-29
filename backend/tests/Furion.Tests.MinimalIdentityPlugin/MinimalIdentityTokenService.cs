// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Tests.MinimalIdentityPlugin;

/// <summary>
/// 最简身份插件的自签令牌服务
/// </summary>
/// <remarks>
/// 用 HMACSHA256 自签令牌，载荷是 Base64Url 的用户名与过期时刻。
/// 不依赖任何 JWT 库，宿主只经认证接口消费令牌。
/// 令牌有效期 1 小时，签名比较走定长算法。
/// </remarks>
internal sealed class MinimalIdentityTokenService
{
    /// <summary>
    /// 签名密钥
    /// </summary>
    private static readonly byte[] s_signingKey = Encoding.UTF8.GetBytes("minimal-identity-acceptance-signing-key");

    /// <summary>
    /// 令牌有效期
    /// </summary>
    private static readonly TimeSpan s_lifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// 签发令牌
    /// </summary>
    /// <param name="username">用户名</param>
    /// <returns>令牌串</returns>
    public string Issue(string username)
    {
        var expires = DateTimeOffset.UtcNow.Add(s_lifetime).ToUnixTimeSeconds();
        var payload = Base64UrlEncode(Encoding.UTF8.GetBytes(username + "|" + expires.ToString(CultureInfo.InvariantCulture)));
        return payload + "." + Sign(payload);
    }

    /// <summary>
    /// 校验令牌
    /// </summary>
    /// <param name="token">令牌串</param>
    /// <returns>合法时返回主体，否则为空</returns>
    public ClaimsPrincipal? Validate(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var segments = token.Split('.');
        if (segments.Length != 2 || !FixedTimeEquals(Sign(segments[0]), segments[1]))
        {
            return null;
        }

        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Base64UrlDecode(segments[0]));
        }
        catch (FormatException)
        {
            return null;
        }

        var parts = decoded.Split('|');
        if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expires))
        {
            return null;
        }

        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= expires)
        {
            return null;
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, parts[0]), new Claim(ClaimTypes.NameIdentifier, parts[0])], "minimal");
        return new ClaimsPrincipal(identity);
    }

    /// <summary>
    /// 计算签名
    /// </summary>
    /// <param name="payload">载荷</param>
    /// <returns>签名的 Base64Url 文本</returns>
    private static string Sign(string payload)
        => Base64UrlEncode(HMACSHA256.HashData(s_signingKey, Encoding.ASCII.GetBytes(payload)));

    /// <summary>
    /// 定长比较两个 Base64Url 文本
    /// </summary>
    /// <param name="left">左侧文本</param>
    /// <param name="right">右侧文本</param>
    /// <returns>相等返回真</returns>
    private static bool FixedTimeEquals(string left, string right)
        => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));

    /// <summary>
    /// Base64Url 编码
    /// </summary>
    /// <param name="bytes">字节</param>
    /// <returns>Base64Url 文本</returns>
    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// Base64Url 解码
    /// </summary>
    /// <param name="text">Base64Url 文本</param>
    /// <returns>字节</returns>
    private static byte[] Base64UrlDecode(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        padded = (padded.Length % 4) switch
        {
            2 => padded + "==",
            3 => padded + "=",
            _ => padded,
        };
        return Convert.FromBase64String(padded);
    }
}
