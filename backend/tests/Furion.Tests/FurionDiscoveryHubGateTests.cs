// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 发现中枢装载闸的隔离测试
/// </summary>
/// <remarks>
/// 单个慢来源装载不得阻塞其他插件的来源登记。
/// </remarks>
public sealed class FurionDiscoveryHubGateTests
{
    /// <summary>
    /// 验证慢插件装载期间其他插件仍可登记来源
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SlowSourceLoad_DoesNotBlockAnotherPluginRegistration(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = TimeSpan.FromSeconds(20) }
        };
        var hub = new FurionDiscoveryHub(eventBus: null, store: null,
            logger: NullLogger<FurionDiscoveryHub>.Instance, timeProvider: TimeProvider.System, options: options);
        var slowEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim(false);
        var declaration = new FurionDiscoveryDeclaration(
            "hub-gate-isolation",
            match =>
            {
                if (match.Source.PluginId == "gate-slow-a")
                {
                    slowEntered.TrySetResult();
                    release.Wait(TimeSpan.FromSeconds(20));
                }

                return null;
            },
            manifestTypeNames: [typeof(FurionDiscoveryHubGateTests).FullName!, typeof(FurionDiscoveryHub).FullName!]);
        await hub.DeclareAsync(declaration);

        var slowSource = TestHelpers.DiscoverySource("gate-slow-a", "gate-a-source",
            typeof(FurionDiscoveryHubGateTests).Assembly, "hash-a");
        var fastSource = TestHelpers.DiscoverySource("gate-fast-b", "gate-b-source",
            typeof(FurionDiscoveryHub).Assembly, "hash-b");

        var slowRegistration = Task.Run(() => hub.RegisterSourceAsync(slowSource), cancellationToken);
        await slowEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        var fastTask = hub.RegisterSourceAsync(fastSource);
        var fastRegistration = await fastTask.WaitAsync(TimeSpan.FromSeconds(8), cancellationToken);

        await Assert.That(fastRegistration.Registered).IsTrue()
            .Because("a slow source load of one plugin must not serialize the registration of another plugin");

        release.Set();
        var slowResult = await slowRegistration.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(slowResult.Registered).IsTrue();
        fastRegistration.Dispose();
        slowResult.Dispose();
    }
}
