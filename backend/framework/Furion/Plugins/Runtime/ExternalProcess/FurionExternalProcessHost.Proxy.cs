// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 外部进程宿主的代理目标查询
/// </summary>
internal sealed partial class FurionExternalProcessHost
{
    /// <summary>
    /// 插件进程是否在运行
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>是否在运行</returns>
    public bool IsRunning(string pluginId)
    {
        lock (_entriesSync)
        {
            return _entries.TryGetValue(pluginId, out var entry) && !entry.HasExitedSafely();
        }
    }

    /// <summary>
    /// 查询反代目标端口
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="port">回环端口，无目标时为 0</param>
    /// <param name="token">宿主到子进程的通道令牌，无目标时为空</param>
    /// <returns>是否存在反代目标</returns>
    public bool TryGetProxyTarget(string pluginId, out int port, out string? token)
        => TryGetProxyTarget(pluginId, FurionPluginMountSlot.Plugin, out port, out token, out _);

    /// <summary>
    /// 按挂载槽位查询反代目标端口
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="mountAt">挂载槽位</param>
    /// <param name="port">回环端口，无目标时为 0</param>
    /// <param name="token">宿主到子进程的通道令牌，无目标时为空</param>
    /// <returns>是否存在反代目标</returns>
    public bool TryGetProxyTarget(string pluginId, FurionPluginMountSlot mountAt, out int port, out string? token)
        => TryGetProxyTarget(pluginId, mountAt, out port, out token, out _);

    /// <summary>
    /// 按挂载槽位查询反代目标与路径保留标记
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="mountAt">挂载槽位</param>
    /// <param name="port">回环端口，无目标时为 0</param>
    /// <param name="token">宿主到子进程的通道令牌，无目标时为空</param>
    /// <param name="preservePath">是否保留完整公开路径，无目标时为假</param>
    /// <returns>是否存在反代目标</returns>
    public bool TryGetProxyTarget(string pluginId, FurionPluginMountSlot mountAt, out int port, out string? token, out bool preservePath)
    {
        lock (_entriesSync)
        {
            if (_entries.TryGetValue(pluginId, out var entry) && entry.MountAt == mountAt && !entry.HasExitedSafely())
            {
                port = entry.Port;
                token = entry.ChannelToken;
                preservePath = entry.MountAt is FurionPluginMountSlot.Plugin
                    && entry.PublicBasePath.Length > 0;
                return true;
            }
        }
        token = null;
        port = 0;
        preservePath = false;
        return false;
    }

    /// <summary>
    /// 查询独占挂载槽位的反代目标端口
    /// </summary>
    /// <param name="mountAt">挂载槽位</param>
    /// <param name="port">回环端口，无目标时为 0</param>
    /// <param name="token">宿主到子进程的通道令牌，无目标时为空</param>
    /// <returns>是否存在反代目标</returns>
    public bool TryGetProxyTarget(FurionPluginMountSlot mountAt, out int port, out string? token)
    {
        lock (_entriesSync)
        {
            if (_slotEntries.TryGetValue(mountAt, out var entry) && !entry.HasExitedSafely())
            {
                port = entry.Port;
                token = entry.ChannelToken;
                return true;
            }
        }
        token = null;
        port = 0;
        return false;
    }

    /// <summary>
    /// 登记管理槽或根槽条目，调用方须持条目锁
    /// </summary>
    /// <param name="entry">进程条目</param>
    private void TrackSlot(FurionExternalProcessEntry entry)
    {
        if (entry.MountAt is FurionPluginMountSlot.Admin or FurionPluginMountSlot.Root)
        {
            _slotEntries[entry.MountAt] = entry;
        }
    }

    /// <summary>
    /// 摘除管理槽或根槽条目，调用方须持条目锁
    /// </summary>
    /// <param name="entry">进程条目</param>
    private void UntrackSlot(FurionExternalProcessEntry entry)
    {
        if (entry.MountAt is FurionPluginMountSlot.Admin or FurionPluginMountSlot.Root
            && _slotEntries.TryGetValue(entry.MountAt, out var current)
            && ReferenceEquals(current, entry))
        {
            _slotEntries.Remove(entry.MountAt);
        }
    }
}
