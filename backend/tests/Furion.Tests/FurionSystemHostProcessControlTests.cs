// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 宿主进程控制的失败路径测试
/// </summary>
/// <remarks>
/// 单元测试只覆盖启动失败分支，成功路径由真机演练验证。
/// 必须返回失败结果并说明原因，不能把 Win32 异常抛给调用方。
/// </remarks>
public sealed class FurionSystemHostProcessControlTests
{
    /// <summary>
    /// 验证可执行文件不存在时返回失败结果而不是抛异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartAsync_NonexistentExecutable_ReturnsFailure(CancellationToken cancellationToken)
    {
        var control = new FurionSystemHostProcessControl();
        var startInfo = new ProcessStartInfo("furion-no-such-host-" + Guid.NewGuid().ToString("N"));
        var launched = 0;

        var (success, failureReason) = await control.TryStartAsync(startInfo, () => launched++, cancellationToken);

        await Assert.That(success).IsFalse();
        await Assert.That(failureReason).IsNotNull();
        await Assert.That(failureReason!).Contains("could not be started");
        await Assert.That(launched).IsEqualTo(0);
    }

    /// <summary>
    /// 验证启动与准备信号到达后立即回调旧实例，而不是等就绪信号
    /// </summary>
    /// <remarks>
    /// 旧实例要在新实例绑定端口前释放端口，回调若排在就绪之后，同端口重启必然失败。
    /// 子进程只写启动与准备信号、不写就绪信号，用失败路径卡住回调时机。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartAsync_LaunchedAndPreparedSignals_RunsCallbackBeforeReadiness(CancellationToken cancellationToken)
    {
        var control = new FurionSystemHostProcessControl();
        var launched = 0;
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "echo furion>%FURION_RESTART_LAUNCHED_FILE% & echo furion>%FURION_RESTART_PREPARED_FILE% & timeout /t 2 /nobreak >nul" } }
            : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", "printf furion > \"$FURION_RESTART_LAUNCHED_FILE\"; printf furion > \"$FURION_RESTART_PREPARED_FILE\"; sleep 2" } };
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;

        var (success, failureReason) = await control.TryStartAsync(startInfo, () => launched++, cancellationToken);

        await Assert.That(success).IsFalse();
        await Assert.That(failureReason).IsNotNull();
        await Assert.That(launched).IsEqualTo(1);
    }

    /// <summary>
    /// 验证停机延迟固定为 500 毫秒
    /// </summary>
    [Test]
    public async Task StopDelay_IsFiveHundredMilliseconds()
    {
        var control = new FurionSystemHostProcessControl();

        await Assert.That(control.StopDelay).IsEqualTo(TimeSpan.FromMilliseconds(500));
    }
}
