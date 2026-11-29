// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件失败事件错误码契约的测试
/// </summary>
/// <remarks>
/// 插件失败事件用不同错误码区分启动失败与进程型插件意外退出。
/// 消费方按错误码判断失败原因，两种语义不能共用同一个码。
/// </remarks>
public sealed class FurionPluginEventContractTests
{
    /// <summary>
    /// 验证进程型插件意外退出事件带进程退出错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProcessExit_UsesProcessExitCode(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(environmentName: "Production");
        var manifest = new FurionPluginManifest
        {
            Id = "proc-exit",
            Name = "proc-exit",
            Version = "1.0.0",
            Entry = "proc-exit.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await testContext.InstallAsync(manifest, cancellationToken: cancellationToken);

        FurionPluginFailedEvent? published = null;
        testContext.Bus.Subscribe<FurionPluginFailedEvent>((failed, _) => { published = failed; return Task.CompletedTask; }, "test");

        await ((IFurionPluginActivationContext)testContext.Registry).HandleExternalProcessUnexpectedExitAsync("proc-exit", 1);

        await Assert.That(published).IsNotNull();
        await Assert.That(published!.ErrorCode).IsEqualTo(FurionDefaults.PluginProcessUnexpectedExitCode)
            .Because("an external process crash must publish plugin.process_unexpected_exit, not plugin.activation_failed");
    }

    /// <summary>
    /// 验证启动失败事件保留激活失败错误码
    /// </summary>
    [Test]
    public async Task ActivationFailure_UsesActivationFailedCode()
    {
        var failed = new FurionPluginFailedEvent("demo", "boom");

        await Assert.That(failed.ErrorCode).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
    }
}
