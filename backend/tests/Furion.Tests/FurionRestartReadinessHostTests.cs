// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 受管重启就绪信号宿主服务测试
/// </summary>
/// <remarks>
/// 启动信号在宿主启动前写出，就绪信号在应用启动事件触发后写出。
/// 信号文件路径经环境变量传入。
/// 用例串行执行并恢复原环境变量。
/// </remarks>
public sealed class FurionRestartReadinessHostTests
{
    /// <summary>
    /// 验证应用启动事件触发后写入就绪信号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplicationStarted_WritesReadinessSignal(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), "furion-readiness-test-" + Guid.NewGuid().ToString("N") + ".ready");
        var variable = FurionHostLifecycle.RestartReadyFileEnvironmentVariable;
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, path);
            var lifetime = new TestLifetime();
            var host = new FurionRestartReadinessHost(lifetime, NullLogger<FurionRestartReadinessHost>.Instance);

            await host.StartAsync(cancellationToken);
            lifetime.Start();

            await Assert.That(SpinWait.SpinUntil(() => File.Exists(path), TimeSpan.FromSeconds(5))).IsTrue().Because("the readiness signal file must be written after ApplicationStarted.");
            await Assert.That(string.IsNullOrWhiteSpace(await File.ReadAllTextAsync(path, cancellationToken))).IsFalse();
            await host.StopAsync(cancellationToken);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
            File.Delete(path);
        }
    }

    /// <summary>
    /// 验证启动信号在宿主启动之前写出
    /// </summary>
    [Test]
    public async Task SignalLaunched_WritesLaunchSignalBeforeHostStart()
    {
        var path = Path.Combine(Path.GetTempPath(), "furion-launch-test-" + Guid.NewGuid().ToString("N") + ".launched");
        var variable = FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable;
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, path);
            FurionRestartReadinessHost.SignalLaunched(NullLogger<FurionRestartReadinessHost>.Instance);

            await Assert.That(File.Exists(path)).IsTrue().Because("the launch signal must be written before the host binds its port.");
            await Assert.That(string.IsNullOrWhiteSpace(File.ReadAllText(path))).IsFalse();
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
            File.Delete(path);
        }
    }

    /// <summary>
    /// 验证宿主服务启动时不写启动信号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_DoesNotWriteLaunchSignal(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), "furion-launch-test-" + Guid.NewGuid().ToString("N") + ".launched");
        var variable = FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable;
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, path);
            var host = new FurionRestartReadinessHost(new TestLifetime(), NullLogger<FurionRestartReadinessHost>.Instance);

            await host.StartAsync(cancellationToken);

            await Assert.That(File.Exists(path)).IsFalse().Because("the launch signal is written by UseFurion before the port is bound, not by the hosted service.");
            await host.StopAsync(cancellationToken);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
            File.Delete(path);
        }
    }

    /// <summary>
    /// 测试用应用生命周期
    /// </summary>
    private sealed class TestLifetime : IHostApplicationLifetime
    {
        /// <summary>
        /// 应用启动取消源
        /// </summary>
        private readonly CancellationTokenSource _started = new();

        /// <summary>
        /// 应用停止中取消源
        /// </summary>
        private readonly CancellationTokenSource _stopping = new();

        /// <summary>
        /// 应用已停止取消源
        /// </summary>
        private readonly CancellationTokenSource _stopped = new();

        /// <inheritdoc />
        public CancellationToken ApplicationStarted => _started.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => _stopping.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => _stopped.Token;

        /// <inheritdoc />
        public void StopApplication()
        {
        }

        /// <summary>
        /// 触发应用启动事件
        /// </summary>
        public void Start() => _started.Cancel();
    }
}
