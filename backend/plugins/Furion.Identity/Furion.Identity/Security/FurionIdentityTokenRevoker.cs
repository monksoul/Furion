// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Plugins.Scope;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace Furion.Identity.Security;

/// <summary>
/// 令牌吊销实现
/// </summary>
/// <remarks>
/// 吊销后访问令牌下次校验即失效，刷新令牌同时作废。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
/// <param name="timeProvider">时钟，默认空时用系统时钟</param>
/// <param name="audit">登录审计存储，默认空时不落审计</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器，默认空时不记客户端地址</param>
/// <param name="pluginIdentity">插件身份，默认空时用本地凭据</param>
/// <param name="logger">日志记录器，默认空时不记录审计失败</param>
internal sealed class FurionIdentityTokenRevoker(
    FurionIdentityDbContext db,
    TimeProvider? timeProvider = null,
    IFurionAuthAuditStore? audit = null,
    IHttpContextAccessor? httpContextAccessor = null,
    IFurionPluginIdentity? pluginIdentity = null,
    ILogger<FurionIdentityTokenRevoker>? logger = null) : IFurionTokenRevoker
{
    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 审计里的认证提供方标识
    /// </summary>
    private readonly string _providerId = pluginIdentity?.PluginId ?? FurionIdentityProviders.Local;

    /// <inheritdoc />
    public async Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return;
        }

        await FurionIdentityTokenRevocation.RevokeAsync(db, [id], _timeProvider, audit, ResolveClientAddress(), providerId: _providerId, logger: logger, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户标识集合为空时抛出</exception>
    public async Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = new List<int>(userIds.Count);
        foreach (var userId in userIds)
        {
            if (int.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                ids.Add(id);
            }
        }

        await FurionIdentityTokenRevocation.RevokeAsync(db, ids, _timeProvider, audit, ResolveClientAddress(), providerId: _providerId, logger: logger, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取客户端地址
    /// </summary>
    /// <returns>客户端地址，取不到时为空</returns>
    private string? ResolveClientAddress() => httpContextAccessor?.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
