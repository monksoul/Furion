// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Sandbox.HostMonitoring;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主监控模块登记测试
/// </summary>
/// <remarks>
/// 验证模块登记后能从容器解析监控读取面与同实例采样后台服务。
/// </remarks>
public sealed class FurionSandboxHostModuleRegistrationTests
{
    /// <summary>
    /// 验证宿主监控服务可由原生容器解析并生成快照
    /// </summary>
    [Test]
    public async Task AddHostMonitoring_ResolvesMonitorAndSharedSampler()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<IHostEnvironment>(new FurionSandboxHostTestEnvironment());
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IFurionProcessRuntimeObservation>(new FurionSandboxHostTestRuntimeObservation
        {
            Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, DateTimeOffset.UtcNow, 1, null, 4096, null, null)
        });
        services.AddSingleton<IFurionSandboxHostResourceProbe>(new FurionSandboxHostTestProbe
        {
            Memory = new FurionSandboxHostMemoryReading(2000, 500),
            PhysicalCores = 2,
            ProcessCount = 57
        });

        FurionSandboxModule.AddHostMonitoring(services);
        using var provider = services.BuildServiceProvider();
        var monitor = provider.GetRequiredService<IFurionSandboxHostMonitor>();
        var sampler = provider.GetRequiredService<FurionSandboxHostMetricsSampler>();
        var hosted = provider.GetServices<IHostedService>().OfType<FurionSandboxHostMetricsSampler>().ToArray();

        await Assert.That(monitor).IsTypeOf<FurionSandboxHostMonitor>();
        await Assert.That(hosted.Length).IsEqualTo(1);
        await Assert.That(hosted[0]).IsSameReferenceAs(sampler);
        var snapshot = monitor.CreateSnapshot();
        await Assert.That(snapshot.SystemInfo.OperatingSystem).IsNotEmpty();
        await Assert.That(snapshot.Hardware.PhysicalCores).IsEqualTo(2);
        await Assert.That(snapshot.Hardware.ProcessCount).IsEqualTo(57);
        await Assert.That(snapshot.ApplicationInfo.ProcessWorkingSetBytes).IsEqualTo(4096);
        await Assert.That(snapshot.Hardware.MemoryUsagePercent).IsEqualTo(75d);
        await Assert.That(snapshot.Hardware.SampledAtUtc).IsEqualTo(snapshot.Trend.Samples[0].TimestampUtc);
    }

    /// <summary>
    /// 验证未预先登记探针时使用真实探针
    /// </summary>
    [Test]
    public async Task AddHostMonitoring_UsesRealProbeByDefault()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<IHostEnvironment>(new FurionSandboxHostTestEnvironment());
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IFurionProcessRuntimeObservation>(new FurionSandboxHostTestRuntimeObservation
        {
            Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, DateTimeOffset.UtcNow, 1, null, 4096, null, null)
        });

        FurionSandboxModule.AddHostMonitoring(services);
        using var provider = services.BuildServiceProvider();
        var probe = provider.GetRequiredService<IFurionSandboxHostResourceProbe>();

        await Assert.That(probe).IsTypeOf<FurionSandboxHostResourceProbe>();
    }
}
