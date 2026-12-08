// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 子进程树的跨平台归属与终止
/// </summary>
/// <remarks>
/// Windows 在创建进程时完成整树归属，宿主崩溃时连带终止。
/// Linux 与 macOS 按进程组终止，覆盖全部后代。
/// Linux 与 Android 由 KillOnParentExit 在宿主死亡时终止子进程。
/// </remarks>
internal static class FurionProcessTree
{
    /// <summary>
    /// 把子进程纳入整树归属
    /// </summary>
    /// <remarks>
    /// 成功后由进程条目按进程组终止。
    /// 归属失败只记警告，终止退回托管整树终止。
    /// 确认期间不阻塞调用线程。
    /// </remarks>
    /// <param name="process">子进程</param>
    /// <param name="entry">进程型插件运行条目</param>
    /// <param name="logger">日志记录器，默认空时不记录归属降级</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal static async Task AssignChildAsync(Process process, FurionExternalProcessEntry entry, ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            if (await FurionUnixProcessLifetime.ConfirmOwnProcessGroupAsync(process.Id, attempts: 40, delay: TimeSpan.FromMilliseconds(25), cancellationToken: cancellationToken).ConfigureAwait(false))
            {
                entry.UnixProcessGroupId = process.Id;
            }
            else
            {
                logger?.LogWarning("Placing plugin process {PluginId} in its own process group failed; the tree falls back to managed whole-tree termination.", entry.PluginId);
            }
        }
    }

    /// <summary>
    /// 对整棵进程树发终止信号
    /// </summary>
    /// <remarks>
    /// 有进程组时按组发信号，否则退回托管整树终止。
    /// 优雅终止为真时调用方要限时等待，超时后再发一次强制信号。
    /// </remarks>
    /// <param name="entry">进程型插件运行条目</param>
    /// <param name="graceful">为真时发优雅终止信号，否则发强制终止信号</param>
    internal static void SignalTree(FurionExternalProcessEntry entry, bool graceful)
    {
        if (entry.UnixProcessGroupId > 0)
        {
            FurionUnixProcessLifetime.SignalGroup(entry.UnixProcessGroupId, kill: !graceful);
            return;
        }

        entry.Process.Kill(entireProcessTree: true);
    }
}
