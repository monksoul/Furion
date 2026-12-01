// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 插件模块应用期装配测试
/// </summary>
/// <remarks>
/// 模块数由插件决定。
/// <c>ConfigureApp</c> 必须共享同一份启动预算。
/// 不能每个模块各拿一份完整超时。
/// </remarks>
public sealed class FurionPluginModuleApplicatorTests
{
    /// <summary>
    /// 验证多个模块共享同一份启动预算
    /// </summary>
    [Test]
    public async Task ApplyAppPhase_SharesStartupBudgetAcrossModules()
    {
        var modules = new (string ModuleName, Action<FurionModuleAppContext> ConfigureApp)[]
        {
            ("ProbeModule", BlockingConfigureApp),
            ("ProbeModule2", BlockingConfigureApp),
            ("ProbeModule3", BlockingConfigureApp)
        };
        var timeProvider = TimeProvider.System;

        static void BlockingConfigureApp(FurionModuleAppContext _)
        {
            using var payloadGate = new ManualResetEventSlim(false);
            payloadGate.Wait(TimeSpan.FromMilliseconds(150));
        }

        await Assert.That(() => FurionPluginModuleApplicator.ApplyAppPhaseAsync(
            modules,
            static () => null!,
            TimeSpan.FromMilliseconds(200),
            timeProvider.GetTimestamp(),
            "budget-probe",
            NullLogger.Instance,
            timeProvider,
            CancellationToken.None)).Throws<FurionPluginOperationException>();
    }
}
