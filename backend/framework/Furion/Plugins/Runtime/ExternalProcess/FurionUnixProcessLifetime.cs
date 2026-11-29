// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// Unix libc 进程控制原语
/// </summary>
/// <remarks>
/// 仅在 Linux 与 macOS 调用。
/// 子进程单独成组后按组发信号，Linux 子进程另有父死信号。
/// </remarks>
internal static partial class FurionUnixProcessLifetime
{
    /// <summary>
    /// 终止信号
    /// </summary>
    /// <remarks>
    /// POSIX 信号值，Linux 与 macOS 一致。
    /// </remarks>
    private const int SigTerm = 15;

    /// <summary>
    /// 强制终止信号
    /// </summary>
    /// <remarks>
    /// POSIX 信号值，不可被捕获。
    /// </remarks>
    private const int SigKill = 9;

    /// <summary>
    /// 登记父死信号的 prctl 选项
    /// </summary>
    /// <remarks>
    /// Linux 专属，值为 1，macOS 不支持。
    /// </remarks>
    private const int PrSetPdeathsig = 1;

    /// <summary>
    /// 是否为支持进程组原语的 Unix 平台
    /// </summary>
    private static bool IsSupported => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    /// <summary>
    /// 把子进程放进以自己为首的独立进程组
    /// </summary>
    /// <remarks>
    /// 失败时调用方不写入组号，终止退回托管整树终止。
    /// </remarks>
    /// <param name="pid">子进程标识</param>
    /// <returns>成功为真，失败为假</returns>
    internal static bool PutInOwnProcessGroup(int pid)
    {
        if (!IsSupported)
        {
            return false;
        }

        var result = OperatingSystem.IsLinux() ? SetPgidLinux(pid, pid) : SetPgidMacos(pid, pid);
        if (result == 0)
        {
            return true;
        }

        try
        {
            return (OperatingSystem.IsLinux() ? GetPgidLinux(pid) : GetPgidMacos(pid)) == pid;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 用 setsid 启动器让子进程独立成组
    /// </summary>
    /// <remarks>
    /// 仅在 Linux 生效，找不到 setsid 时返回假，调用方保持原启动方式。
    /// 只改写可执行文件与参数，重定向、工作目录与环境变量原样保留。
    /// </remarks>
    /// <param name="startInfo">待改写的启动参数</param>
    /// <returns>已包启动器返回真</returns>
    /// <exception cref="ArgumentNullException">启动参数为空时抛出</exception>
    internal static bool TryWrapWithSessionLeader(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        var setsid = ResolveSessionLeaderPath();
        if (setsid is null)
        {
            return false;
        }

        var command = startInfo.FileName;
        var arguments = startInfo.ArgumentList.ToArray();
        startInfo.FileName = setsid;
        startInfo.ArgumentList.Clear();
        startInfo.ArgumentList.Add("--wait");
        startInfo.ArgumentList.Add(command);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return true;
    }

    /// <summary>
    /// 确认子进程已成为自己进程组的组长
    /// </summary>
    /// <remarks>
    /// 到上限仍不成立时返回假，调用方退回托管整树终止。
    /// </remarks>
    /// <param name="pid">子进程标识</param>
    /// <param name="attempts">确认次数上限</param>
    /// <param name="delay">每次确认之间的间隔</param>
    /// <returns>确认成功返回真</returns>
    internal static bool ConfirmOwnProcessGroup(int pid, int attempts, TimeSpan delay)
    {
        if (!IsSupported || attempts <= 0)
        {
            return false;
        }

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            if (PutInOwnProcessGroup(pid))
            {
                return true;
            }

            if (attempt + 1 < attempts)
            {
                Thread.Sleep(delay);
            }
        }

        return false;
    }

    /// <summary>
    /// 查找 setsid 启动器
    /// </summary>
    /// <returns>启动器路径，找不到返回空</returns>
    private static string? ResolveSessionLeaderPath()
    {
        foreach (var candidate in new[] { "/usr/bin/setsid", "/bin/setsid" })
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// 向整个进程组发送终止信号
    /// </summary>
    /// <remarks>
    /// 覆盖组长与全部后代。
    /// </remarks>
    /// <param name="processGroupId">进程组标识</param>
    /// <param name="kill">为真发强制终止信号，否则发优雅终止信号</param>
    internal static void SignalGroup(int processGroupId, bool kill)
    {
        if (!IsSupported || processGroupId <= 0)
        {
            return;
        }

        var signal = kill ? SigKill : SigTerm;
        _ = OperatingSystem.IsLinux() ? KillLinux(-processGroupId, signal) : KillMacos(-processGroupId, signal);
    }

    /// <summary>
    /// 子进程侧初始化进程组与父死信号
    /// </summary>
    /// <remarks>
    /// 各步失败都不影响子进程启动。
    /// </remarks>
    internal static void InitializeChildProcess()
    {
        if (IsSupported)
        {
            try
            {
                _ = OperatingSystem.IsLinux() ? SetPgidLinux(0, 0) : SetPgidMacos(0, 0);
            }
            catch
            {
            }
        }

        InstallParentDeathSignal();
    }

    /// <summary>
    /// 子进程侧登记父死信号
    /// </summary>
    /// <remarks>
    /// 仅 Linux 生效，macOS 调用为空操作。
    /// 父进程异常死亡时内核向子进程发 SIGTERM。
    /// 登记失败不影响子进程启动，已被 init 收养时子进程直接退出。
    /// </remarks>
    internal static void InstallParentDeathSignal()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        try
        {
            _ = PrctlLinux(PrSetPdeathsig, SigTerm, 0, 0, 0);
            if (GetParentProcessIdLinux() <= 1)
            {
                Environment.Exit(0);
            }
        }
        catch
        {
        }
    }

    /// <summary>
    /// 把子进程归入独立进程组
    /// </summary>
    /// <param name="pid">目标进程标识</param>
    /// <param name="groupId">目标进程组标识</param>
    /// <returns>成功为 0，失败为 -1</returns>
    [DllImport("libc", EntryPoint = "setpgid", SetLastError = true)]
    private static extern int SetPgidLinux(int pid, int groupId);

    /// <summary>
    /// 向进程或进程组发信号
    /// </summary>
    /// <param name="pid">目标，负值为进程组</param>
    /// <param name="signal">信号编号</param>
    /// <returns>成功为 0，失败为 -1</returns>
    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int KillLinux(int pid, int signal);

    /// <summary>
    /// 读取进程组标识
    /// </summary>
    /// <param name="pid">目标进程标识</param>
    /// <returns>进程组标识，失败返回 -1</returns>
    [DllImport("libc", EntryPoint = "getpgid", SetLastError = true)]
    private static extern int GetPgidLinux(int pid);

    /// <summary>
    /// 读取父进程标识
    /// </summary>
    /// <returns>父进程标识</returns>
    [DllImport("libc", EntryPoint = "getppid")]
    private static extern int GetParentProcessIdLinux();

    /// <summary>
    /// 设置父死信号
    /// </summary>
    /// <param name="option">prctl 选项</param>
    /// <param name="arg2">信号编号</param>
    /// <param name="arg3">保留</param>
    /// <param name="arg4">保留</param>
    /// <param name="arg5">保留</param>
    /// <returns>成功为 0，失败为 -1</returns>
    [DllImport("libc", EntryPoint = "prctl", SetLastError = true)]
    private static extern int PrctlLinux(int option, ulong arg2, ulong arg3, ulong arg4, ulong arg5);

    /// <summary>
    /// 把子进程归入独立进程组，macOS 版
    /// </summary>
    /// <param name="pid">目标进程标识</param>
    /// <param name="groupId">目标进程组标识</param>
    /// <returns>成功为 0，失败为 -1</returns>
    [DllImport("libSystem.B.dylib", EntryPoint = "setpgid", SetLastError = true)]
    private static extern int SetPgidMacos(int pid, int groupId);

    /// <summary>
    /// 读取进程组标识，macOS 版
    /// </summary>
    /// <param name="pid">目标进程标识</param>
    /// <returns>进程组标识，失败返回 -1</returns>
    [DllImport("libSystem.B.dylib", EntryPoint = "getpgid", SetLastError = true)]
    private static extern int GetPgidMacos(int pid);

    /// <summary>
    /// 向进程或进程组发信号，macOS 版
    /// </summary>
    /// <param name="pid">目标，负值为进程组</param>
    /// <param name="signal">信号编号</param>
    /// <returns>成功为 0，失败为 -1</returns>
    [DllImport("libSystem.B.dylib", EntryPoint = "kill", SetLastError = true)]
    private static extern int KillMacos(int pid, int signal);
}
