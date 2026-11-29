// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 当前请求的租户上下文
/// </summary>
/// <remarks>
/// 切换只在当前异步调用链内生效。
/// 子作用域切换不影响父作用域，也不会跨请求泄漏。
/// 没有租户时按宿主域处理。
/// </remarks>
internal sealed class FurionTenant : IFurionTenant, IFurionTenantScope
{
    /// <summary>
    /// 当前租户
    /// </summary>
    private readonly AsyncLocal<FurionTenantIdentity?> _current = new();

    /// <inheritdoc />
    public FurionTenantIdentity? Current => _current.Value;

    /// <inheritdoc />
    public string? TenantId => _current.Value?.TenantId;

    /// <inheritdoc />
    public string? KeyPrefix => _current.Value is { } tenant ? tenant.TenantId + FurionDefaults.TenantKeySeparator : null;

    /// <inheritdoc />
    public IDisposable Change(FurionTenantIdentity? tenant) => new FurionTenantScope(this, tenant);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">键为空时抛出</exception>
    /// <exception cref="ArgumentException">键为空或只含空白时抛出</exception>
    public string QualifyKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return KeyPrefix is { } prefix ? prefix + key : key;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">路径为空时抛出</exception>
    /// <exception cref="ArgumentException">路径为空、只含空白或不是规范相对路径时抛出</exception>
    public string QualifyPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (Path.IsPathRooted(path)
            || path.Contains('\\')
            || path.Contains(':')
            || path.Split('/').Any(static segment => segment is "" or "." or ".."))
        {
            throw new ArgumentException("Path must be relative and cannot contain rooted segments, ':' or '.'/'..' segments.", nameof(path));
        }

        return _current.Value is { } tenant ? tenant.TenantId + "/" + path : path;
    }

    /// <summary>
    /// 写入当前租户
    /// </summary>
    /// <param name="tenant">目标租户，空表示宿主域</param>
    /// <returns>切换前的租户</returns>
    private FurionTenantIdentity? Apply(FurionTenantIdentity? tenant)
    {
        var previous = _current.Value;
        _current.Value = tenant;
        return previous;
    }

    /// <summary>
    /// 一次租户切换，释放后恢复原租户
    /// </summary>
    /// <remarks>
    /// 可以重复释放，嵌套和并发各自独立。
    /// </remarks>
    /// <param name="tenant">租户上下文</param>
    /// <param name="target">目标租户，空表示宿主域</param>
    private sealed class FurionTenantScope(FurionTenant tenant, FurionTenantIdentity? target) : IDisposable
    {
        /// <summary>
        /// 切换前的租户
        /// </summary>
        private readonly FurionTenantIdentity? _previous = tenant.Apply(target);

        /// <summary>
        /// 是否已释放
        /// </summary>
        private bool _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            tenant.Apply(_previous);
        }
    }
}
