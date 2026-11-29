// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime.ExternalProcess;
using DiagnosticProcess = System.Diagnostics.Process;

namespace Furion.Tests;

/// <summary>
/// 进程型插件条目释放路径的测试
/// </summary>
/// <remarks>
/// 释放与停止可以并发进入，进程句柄只由同一路径释放一次。
/// 释放条目不销毁停止与终止共用的互斥，持有方仍能归还。
/// </remarks>
public sealed class FurionExternalProcessEntryDisposalTests
{
    /// <summary>
    /// 验证释放条目时释放进程句柄且重复释放只释放一次
    /// </summary>
    [Test]
    public async Task Dispose_ReleasesProcessOnce()
    {
        var process = new TrackingProcess();
        var entry = CreateEntry("dispose-once", process);

        entry.Dispose();
        entry.Dispose();

        await Assert.That(process.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证释放条目时正在持有释放互斥的一方仍能归还
    /// </summary>
    [Test]
    public async Task Dispose_WhileReleaseGateIsHeld_LeavesGateUsable()
    {
        var process = new TrackingProcess();
        var entry = CreateEntry("dispose-gate", process);
        var gate = ReleaseGate(entry);
        await gate.WaitAsync();
        try
        {
            entry.Dispose();
            gate.Release();
        }
        finally
        {
            gate.Dispose();
        }

        await Assert.That(process.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证整树终止后释放条目时进程句柄只释放一次
    /// </summary>
    [Test]
    public async Task KillTreeThenDispose_ReleasesProcessOnce()
    {
        var process = new TrackingProcess();
        var entry = CreateEntry("kill-dispose", process);

        await entry.KillTreeAsync();
        entry.Dispose();

        await Assert.That(process.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 构造进程条目
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="process">测试进程</param>
    /// <returns>进程条目</returns>
    private static FurionExternalProcessEntry CreateEntry(string pluginId, DiagnosticProcess process) =>
        new(pluginId, process, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");

    /// <summary>
    /// 读取条目的释放互斥
    /// </summary>
    /// <param name="entry">进程条目</param>
    /// <returns>释放互斥</returns>
    private static SemaphoreSlim ReleaseGate(FurionExternalProcessEntry entry) =>
        (SemaphoreSlim)typeof(FurionExternalProcessEntry)
            .GetField("_releaseGate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(entry)!;

    /// <summary>
    /// 统计释放次数的测试进程
    /// </summary>
    private sealed class TrackingProcess : DiagnosticProcess
    {
        /// <summary>
        /// 已释放次数
        /// </summary>
        public int DisposeCount { get; private set; }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeCount++;
            }

            base.Dispose(disposing);
        }
    }
}
