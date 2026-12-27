// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Web.Frontend;

/// <summary>
/// 单槽前端物理根缓存
/// </summary>
/// <remarks>
/// 管理槽与根槽各持有一个实例。
/// 同一时刻只缓存一个活跃插件的物理根。
/// </remarks>
internal sealed class FurionSingleSlotRootCache
{
    /// <summary>
    /// 缓存同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 缓存占位插件标识
    /// </summary>
    private volatile string? _cachedPluginId;

    /// <summary>
    /// 缓存物理根
    /// </summary>
    private volatile FurionPluginFrontendRoot? _cachedRoot;

    /// <summary>
    /// 当前缓存的占位插件标识
    /// </summary>
    internal string? CachedPluginId => _cachedPluginId;

    /// <summary>
    /// 驱逐归属占位插件的根缓存
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal void Evict(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            if (string.Equals(_cachedPluginId, pluginId, StringComparison.Ordinal))
            {
                Clear();
            }
        }
    }

    /// <summary>
    /// 解析槽位活跃插件的物理根
    /// </summary>
    /// <param name="record">槽位活跃插件记录，空表示无活跃占位</param>
    /// <returns>物理根，无活跃占位、未声明前端或资源目录缺失时为空</returns>
    internal FurionPluginFrontendRoot? Resolve(FurionPluginRecord? record)
    {
        if (record is null)
        {
            if (_cachedPluginId is null && _cachedRoot is null)
            {
                return null;
            }

            lock (_sync)
            {
                Clear();
            }

            return null;
        }

        var pluginId = record.PluginId;
        if (string.Equals(_cachedPluginId, pluginId, StringComparison.Ordinal)
            && _cachedRoot is { IsDisposed: false } cached)
        {
            return cached;
        }

        var frontend = record.Manifest.Frontend;
        FurionPluginFrontendRoot? root;
        FurionPluginFrontendRoot? stale;
        lock (_sync)
        {
            if (string.Equals(_cachedPluginId, pluginId, StringComparison.Ordinal) && _cachedRoot is not null)
            {
                return _cachedRoot;
            }

            if (frontend is null
                || !Directory.Exists(Path.Combine(record.InstallPath, frontend.Path))
                || !FurionPluginFrontendRoot.TryCreate(record.InstallPath, frontend.Path, frontend.Entry, null, out root))
            {
                stale = _cachedRoot;
                _cachedPluginId = null;
                _cachedRoot = null;
                root = null;
            }
            else
            {
                stale = _cachedRoot;
                _cachedRoot = root;
                _cachedPluginId = pluginId;
            }
        }

        stale?.Dispose();
        return root;
    }

    /// <summary>
    /// 清空缓存占位与物理根
    /// </summary>
    private void Clear()
    {
        _cachedPluginId = null;
        _cachedRoot?.Dispose();
        _cachedRoot = null;
    }
}
