// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 外部进程宿主的运行信息查询
/// </summary>
internal sealed partial class FurionExternalProcessHost
{
    /// <summary>
    /// 读取进程型插件的运行信息
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>进程运行信息，进程未运行时为空</returns>
    public FurionPluginProcessRuntime? GetProcessRuntime(string pluginId)
    {
        FurionExternalProcessEntry? entry;
        lock (_entriesSync)
        {
            if (!_entries.TryGetValue(pluginId, out entry))
            {
                return null;
            }
        }

        if (entry.HasExitedSafely())
        {
            return null;
        }

        var snapshot = runtimeObservation.Get(entry.Process.Id);
        if (snapshot is null)
        {
            return null;
        }

        return new FurionPluginProcessRuntime(
            pluginId,
            snapshot.ProcessId,
            snapshot.StartedAtUtc,
            snapshot.UptimeSeconds,
            snapshot.CpuUsagePercent,
            snapshot.WorkingSetBytes,
            snapshot.DiskReadBytesPerSecond,
            snapshot.DiskWriteBytesPerSecond);
    }
}
