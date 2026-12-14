// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;
using Microsoft.AspNetCore.DataProtection;
using System.Globalization;
using System.Security.Cryptography;

namespace Furion.Web.Authentication;

/// <summary>
/// 外部登录跳转用的防伪状态保护器
/// </summary>
/// <remarks>
/// 多实例部署时必须共享数据保护密钥，否则解不开状态串。
/// 状态串有效期 10 分钟。
/// 同一个状态串只能成功校验一次。
/// </remarks>
internal sealed class FurionExternalLoginStateProtector : IDisposable
{
    /// <summary>
    /// 数据保护用途名
    /// </summary>
    private const string Purpose = "Furion.ExternalLogin.State";

    /// <summary>
    /// 数据保护提供程序
    /// </summary>
    private readonly IDataProtectionProvider _protectionProvider;

    /// <summary>
    /// 是否由本保护器释放数据保护提供程序
    /// </summary>
    private readonly bool _ownsProtectionProvider;

    /// <summary>
    /// 载荷字段分隔符
    /// </summary>
    private const char FieldSeparator = '\n';

    /// <summary>
    /// 状态有效期
    /// </summary>
    private static readonly TimeSpan s_lifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 数据保护器
    /// </summary>
    private readonly IDataProtector _protector;

    /// <summary>
    /// 已用状态串记录，构造时必填
    /// </summary>
    private readonly FurionRequestNonceStore _nonces;

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化状态保护器
    /// </summary>
    /// <remarks>
    /// 一次性校验不可关闭。
    /// </remarks>
    /// <param name="protectionProvider">数据保护提供程序</param>
    /// <param name="nonces">已用状态串记录</param>
    /// <param name="timeProvider">时间提供器，默认空取系统时钟</param>
    /// <param name="ownsProtectionProvider">是否由本保护器释放数据保护提供程序，默认否</param>
    /// <exception cref="ArgumentNullException">任一必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">任一必填参数为空或只含空白时抛出</exception>
    public FurionExternalLoginStateProtector(IDataProtectionProvider protectionProvider, FurionRequestNonceStore nonces, TimeProvider? timeProvider = null, bool ownsProtectionProvider = false)
    {
        ArgumentNullException.ThrowIfNull(protectionProvider);
        ArgumentNullException.ThrowIfNull(nonces);
        _protectionProvider = protectionProvider;
        _ownsProtectionProvider = ownsProtectionProvider;
        _protector = protectionProvider.CreateProtector(Purpose);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _nonces = nonces;
    }

    /// <summary>
    /// 释放本保护器拥有的数据保护提供程序
    /// </summary>
    public void Dispose()
    {
        if (_ownsProtectionProvider && _protectionProvider is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    /// <summary>
    /// 生成状态串
    /// </summary>
    /// <param name="providerId">认证方式插件标识</param>
    /// <param name="redirectUri">回调地址</param>
    /// <param name="binding">浏览器绑定串</param>
    /// <param name="codeVerifier">PKCE 代码校验串，空表示不使用 PKCE</param>
    /// <param name="returnTo">登录完成后的站内跳转地址，空表示不跳转</param>
    /// <returns>加密后的状态串</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">任一必填参数为空或只含空白时抛出</exception>
    public string Create(string providerId, string redirectUri, string binding, string? codeVerifier = null, string? returnTo = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(binding);
        var payload = string.Join(FieldSeparator, providerId, binding, _timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), redirectUri, codeVerifier ?? string.Empty, returnTo ?? string.Empty);
        return Convert.ToHexString(_protector.Protect(Encoding.UTF8.GetBytes(payload)));
    }

    /// <summary>
    /// 校验状态串并取回回调地址
    /// </summary>
    /// <param name="state">状态串</param>
    /// <param name="providerId">回调声明的认证方式插件标识</param>
    /// <param name="binding">回调请求带回的浏览器绑定串</param>
    /// <param name="redirectUri">解析出的回调地址</param>
    /// <returns>状态合法、未过期且未使用过时返回真</returns>
    public bool TryConsume(string? state, string providerId, string? binding, out string? redirectUri)
        => TryConsume(state, providerId, binding, out redirectUri, out _);

    /// <summary>
    /// 校验状态串并取回回调地址与代码校验串
    /// </summary>
    /// <param name="state">状态串</param>
    /// <param name="providerId">回调声明的认证方式插件标识</param>
    /// <param name="binding">回调请求带回的浏览器绑定串</param>
    /// <param name="redirectUri">解析出的回调地址</param>
    /// <param name="codeVerifier">解析出的 PKCE 校验串，未使用时为空</param>
    /// <returns>状态合法、未过期且未使用过时返回真</returns>
    public bool TryConsume(string? state, string providerId, string? binding, out string? redirectUri, out string? codeVerifier)
        => TryConsume(state, providerId, binding, out redirectUri, out codeVerifier, out _);

    /// <summary>
    /// 校验状态串并取回回调地址、代码校验串与登录完成后的跳转地址
    /// </summary>
    /// <param name="state">状态串</param>
    /// <param name="providerId">回调声明的认证方式插件标识</param>
    /// <param name="binding">回调请求带回的浏览器绑定串</param>
    /// <param name="redirectUri">解析出的回调地址</param>
    /// <param name="codeVerifier">解析出的 PKCE 校验串，未使用时为空</param>
    /// <param name="returnTo">解析出的站内跳转地址，未指定时为空</param>
    /// <returns>状态合法、未过期且未使用过时返回真</returns>
    public bool TryConsume(string? state, string providerId, string? binding, out string? redirectUri, out string? codeVerifier, out string? returnTo)
    {
        redirectUri = null;
        codeVerifier = null;
        returnTo = null;
        if (string.IsNullOrWhiteSpace(state) || string.IsNullOrEmpty(binding))
        {
            return false;
        }

        string payload;
        try
        {
            payload = Encoding.UTF8.GetString(_protector.Unprotect(Convert.FromHexString(state)));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or ArgumentException)
        {
            return false;
        }

        var fields = payload.Split(FieldSeparator);
        if (fields.Length != 6
            || !string.Equals(fields[0], providerId, StringComparison.OrdinalIgnoreCase)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(fields[1]), Encoding.UTF8.GetBytes(binding))
            || !long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var issuedAt))
        {
            return false;
        }

        if (_timeProvider.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(issuedAt) > s_lifetime)
        {
            return false;
        }

        if (_nonces.TryConsume("oauth-state:" + state, (int)s_lifetime.TotalSeconds, providerId))
        {
            return false;
        }

        redirectUri = fields[3];
        codeVerifier = string.IsNullOrEmpty(fields[4]) ? null : fields[4];
        returnTo = string.IsNullOrEmpty(fields[5]) ? null : fields[5];
        return true;
    }
}
