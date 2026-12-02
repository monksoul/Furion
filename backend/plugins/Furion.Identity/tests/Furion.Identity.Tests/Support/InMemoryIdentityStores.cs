// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;

namespace Furion.Identity.Tests.Support;

/// <summary>
/// 内存实现的外部身份绑定存储
/// </summary>
/// <remarks>
/// 绑定按提供者、外部标识和租户三者定位。
/// 数据放在进程内存里，进程退出即丢。
/// </remarks>
public sealed class InMemoryExternalLoginStore : IFurionExternalLoginStore
{
    /// <summary>
    /// 绑定表
    /// </summary>
    private readonly ConcurrentDictionary<(string ProviderId, string ExternalKey, string TenantId), int> _links = new();

    /// <inheritdoc />
    public Task<int?> FindUserAsync(string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default)
        => Task.FromResult(_links.TryGetValue((providerId, externalKey, tenantId ?? string.Empty), out var userId) ? (int?)userId : null);

    /// <inheritdoc />
    public Task LinkAsync(int userId, string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default)
    {
        _links[(providerId, externalKey, tenantId ?? string.Empty)] = userId;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task UnlinkAsync(int userId, string providerId, string? tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = tenantId ?? string.Empty;
        foreach (var pair in _links.Where(pair => pair.Key.ProviderId == providerId && pair.Value == userId && pair.Key.TenantId == tenant).ToArray())
        {
            _links.TryRemove(pair.Key, out _);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 内存实现的角色与权限存储
/// </summary>
/// <remarks>
/// 权限按角色登记，用户权限按角色汇总。
/// 用户角色按用户与租户保存。
/// 数据放在进程内存里，进程退出即丢。
/// </remarks>
public sealed class InMemoryRoleStore : IFurionRoleStore
{
    /// <summary>
    /// 用户角色表
    /// </summary>
    private readonly ConcurrentDictionary<(int UserId, string TenantId), IReadOnlyList<string>> _roles = new();

    /// <summary>
    /// 角色权限表
    /// </summary>
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _permissions = new(StringComparer.Ordinal);

    /// <summary>
    /// 登记角色权限
    /// </summary>
    /// <param name="role">角色名</param>
    /// <param name="permissions">权限码清单</param>
    public void SetRolePermissions(string role, IReadOnlyList<string> permissions) => _permissions[role] = permissions;

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetRolesAsync(int userId, string tenantId, CancellationToken cancellationToken = default)
        => Task.FromResult(_roles.TryGetValue((userId, tenantId), out var roles) ? roles : []);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetPermissionsAsync(int userId, string tenantId, CancellationToken cancellationToken = default)
    {
        var roles = _roles.TryGetValue((userId, tenantId), out var assigned) ? assigned : [];
        IReadOnlyList<string> permissions = roles.SelectMany(role => _permissions.TryGetValue(role, out var codes) ? codes : []).Distinct(StringComparer.Ordinal).ToArray();
        return Task.FromResult(permissions);
    }

    /// <inheritdoc />
    public Task AssignRolesAsync(int userId, string tenantId, IReadOnlyList<string> roles, CancellationToken cancellationToken = default)
    {
        _roles[(userId, tenantId)] = roles;
        return Task.CompletedTask;
    }
}

/// <summary>
/// 内存实现的登录审计存储
/// </summary>
/// <remarks>
/// 读取按发生时刻倒序。
/// 数据放在进程内存里，进程退出即丢。
/// </remarks>
public sealed class InMemoryAuthAuditStore : IFurionAuthAuditStore
{
    /// <summary>
    /// 审计条目
    /// </summary>
    private readonly List<FurionAuthAuditEntry> _entries = [];

    /// <summary>
    /// 并发保护锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">审计条目为空时抛出</exception>
    public Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_sync)
        {
            _entries.Add(entry);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            IReadOnlyList<FurionAuthAuditEntry> result = take <= 0
                ? []
                : _entries
                    .Select((entry, index) => (Entry: entry, Index: index))
                    .OrderByDescending(item => item.Entry.TimestampUtc)
                    .ThenByDescending(item => item.Index)
                    .Take(take)
                    .Select(item => item.Entry)
                    .ToArray();
            return Task.FromResult(result);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, string? tenantId, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            IReadOnlyList<FurionAuthAuditEntry> result = take <= 0
                ? []
                : _entries
                    .Where(entry => string.IsNullOrEmpty(tenantId) || string.Equals(entry.TenantId, tenantId, StringComparison.Ordinal))
                    .Select((entry, index) => (Entry: entry, Index: index))
                    .OrderByDescending(item => item.Entry.TimestampUtc)
                    .ThenByDescending(item => item.Index)
                    .Take(take)
                    .Select(item => item.Entry)
                    .ToArray();
            return Task.FromResult(result);
        }
    }
}

/// <summary>
/// 内存实现的租户成员关系存储
/// </summary>
/// <remarks>
/// 成员关系按用户与租户成对记录。
/// 数据放在进程内存里，进程退出即丢。
/// </remarks>
public sealed class InMemoryTenantMembershipStore : IFurionTenantMembershipStore
{
    /// <summary>
    /// 成员表
    /// </summary>
    private readonly ConcurrentDictionary<(int UserId, string TenantId), bool> _members = new();

    /// <summary>
    /// 登记成员关系
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识</param>
    public void Add(int userId, string tenantId) => _members[(userId, tenantId)] = true;

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetTenantsAsync(int userId, CancellationToken cancellationToken = default)
        => Task.FromResult((IReadOnlyList<string>)_members.Keys.Where(key => key.UserId == userId).Select(key => key.TenantId).ToArray());

    /// <inheritdoc />
    public Task<bool> IsMemberAsync(int userId, string tenantId, CancellationToken cancellationToken = default)
        => Task.FromResult(_members.ContainsKey((userId, tenantId)));
}
