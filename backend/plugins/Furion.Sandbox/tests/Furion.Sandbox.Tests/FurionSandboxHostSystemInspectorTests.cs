// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Sandbox.HostMonitoring;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using System.Runtime.InteropServices;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主系统信息组装器测试
/// </summary>
/// <remarks>
/// 验证固定信息、资源读数、时区、监听地址与不可用指标。
/// </remarks>
public sealed class FurionSandboxHostSystemInspectorTests
{
    /// <summary>
    /// 验证快照合并系统信息、应用信息、硬件资源与趋势
    /// </summary>
    [Test]
    public async Task CreateSnapshot_MapsSystemApplicationHardwareAndTrend()
    {
        var start = new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime);
        var time = new FakeTimeProvider(start);
        var probe = new FurionSandboxHostTestProbe
        {
            CpuTimes = new FurionSandboxHostCpuTimes(1000, 800),
            Memory = new FurionSandboxHostMemoryReading(10_000, 2_500),
            PhysicalCores = 4,
            ProcessCount = 371,
            SystemUptimeSeconds = 277620.456,
            KernelVersion = "6.8.0-test",
            Disks =
            [
                new FurionSandboxHostDiskReading("C:", "C:\\", "NTFS", "Fixed", 1000, 250),
                new FurionSandboxHostDiskReading("Z:", "Z:\\", "NTFS", "Fixed", 0, 0)
            ]
        };
        var sampler = new FurionSandboxHostMetricsSampler(probe, new FurionSandboxHostTestRuntimeObservation { Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, DateTimeOffset.UtcNow, 1, 5, 640L * 1024 * 1024, null, null) }, time);
        _ = sampler.SampleOnce();
        time.Advance(TimeSpan.FromSeconds(2));
        probe.CpuTimes = new FurionSandboxHostCpuTimes(1200, 900);
        _ = sampler.SampleOnce();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["urls"] = "http://127.0.0.1:5120",
                ["Kestrel:Endpoints:Local:Url"] = "https://localhost:5443"
            })
            .Build();
        var environment = new FurionSandboxHostTestEnvironment { EnvironmentName = "Development" };
        var inspector = new FurionSandboxHostSystemInspector(environment, configuration, probe, sampler, null, time);

        var snapshot = inspector.CreateSnapshot();

        await Assert.That(snapshot.SystemInfo.OperatingSystem).IsNotEmpty();
        await Assert.That(snapshot.SystemInfo.Architecture).IsEqualTo(RuntimeInformation.OSArchitecture.ToString());
        await Assert.That(snapshot.SystemInfo.HostName).IsEqualTo(Environment.MachineName);
        await Assert.That(snapshot.SystemInfo.Is64BitOperatingSystem).IsEqualTo(Environment.Is64BitOperatingSystem);
        await Assert.That(snapshot.SystemInfo.Environment).IsEqualTo("Development");
        await Assert.That(snapshot.SystemInfo.DotNetVersion).IsEqualTo(Environment.Version.ToString());
        await Assert.That(snapshot.SystemInfo.Runtime).IsEqualTo(RuntimeInformation.FrameworkDescription);
        await Assert.That(snapshot.SystemInfo.RuntimeIdentifier).IsEqualTo(RuntimeInformation.RuntimeIdentifier);
        await Assert.That(snapshot.SystemInfo.UptimeSeconds).IsEqualTo(277620.46);
        await Assert.That(snapshot.SystemInfo.KernelVersion).IsEqualTo("6.8.0-test");
        await Assert.That(snapshot.SystemInfo.TimeZone.Id).IsNotEmpty();
        await Assert.That(snapshot.SystemInfo.TimeZone.UtcOffset).Matches("^[+-][0-9]{2}:[0-9]{2}$");
        await Assert.That(snapshot.ApplicationInfo.Version).IsNotEmpty();
        await Assert.That(snapshot.ApplicationInfo.ProcessPath).IsNotEmpty();
        await Assert.That(snapshot.ApplicationInfo.BaseDirectory).IsEqualTo(AppContext.BaseDirectory);
        await Assert.That(snapshot.ApplicationInfo.ProcessId).IsEqualTo(Environment.ProcessId);
        await Assert.That(snapshot.ApplicationInfo.ProcessWorkingSetBytes).IsEqualTo(640L * 1024 * 1024);
        await Assert.That(snapshot.ApplicationInfo.ProcessCpuUsagePercent).IsNotNull();
        await Assert.That(snapshot.ApplicationInfo.UptimeSeconds).IsGreaterThanOrEqualTo(0d);
        await Assert.That(snapshot.ApplicationInfo.ListeningAddresses).IsEquivalentTo(["http://127.0.0.1:5120", "https://localhost:5443"]);
        await Assert.That(snapshot.ApplicationInfo.TimeZone.Id).IsEqualTo(TimeZoneInfo.Local.Id);

        await Assert.That(snapshot.Hardware.LogicalProcessors).IsEqualTo(Environment.ProcessorCount);
        await Assert.That(snapshot.Hardware.PhysicalCores).IsEqualTo(4);
        await Assert.That(snapshot.Hardware.ProcessCount).IsEqualTo(371);
        await Assert.That(snapshot.Hardware.TotalMemoryBytes).IsEqualTo(10_000);
        await Assert.That(snapshot.Hardware.UsedMemoryBytes).IsEqualTo(7_500);
        await Assert.That(snapshot.Hardware.AvailableMemoryBytes).IsEqualTo(2_500);
        await Assert.That(snapshot.Hardware.MemoryUsagePercent).IsEqualTo(75d);
        await Assert.That(snapshot.Hardware.CpuUsagePercent).IsEqualTo(50d);
        await Assert.That(snapshot.Hardware.Disks.Count).IsEqualTo(1);
        await Assert.That(snapshot.Hardware.Disks[0].UsedBytes).IsEqualTo(750);
        await Assert.That(snapshot.Hardware.Disks[0].AvailableBytes).IsEqualTo(250);
        await Assert.That(snapshot.Hardware.Disks[0].UsagePercent).IsEqualTo(75d);
        await Assert.That(snapshot.Hardware.SampledAtUtc).IsEqualTo(start.AddSeconds(2));

        await Assert.That(snapshot.Trend.IntervalSeconds).IsEqualTo(2);
        await Assert.That(snapshot.Trend.Capacity).IsEqualTo(FurionSandboxHostMetricsSampler.Capacity);
        await Assert.That(snapshot.Trend.Samples.Count).IsEqualTo(2);
        await Assert.That(snapshot.Trend.Samples[1].CpuUsagePercent).IsEqualTo(50d);
        await Assert.That(snapshot.Trend.Samples[1].MemoryUsagePercent).IsEqualTo(75d);
    }

    /// <summary>
    /// 验证物理内核数只读取一次并在后续快照复用
    /// </summary>
    [Test]
    public async Task CreateSnapshot_ReadsPhysicalCoresOnce()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var probe = new FurionSandboxHostTestProbe { PhysicalCores = 6 };
        var sampler = new FurionSandboxHostMetricsSampler(probe, new FurionSandboxHostTestRuntimeObservation { Snapshot = new FurionProcessRuntimeSnapshot(Environment.ProcessId, DateTimeOffset.UtcNow, 1, 5, 640L * 1024 * 1024, null, null) }, time);
        var configuration = new ConfigurationBuilder().Build();
        var inspector = new FurionSandboxHostSystemInspector(
            new FurionSandboxHostTestEnvironment(),
            configuration,
            probe,
            sampler,
            null,
            time);

        var first = inspector.CreateSnapshot();
        var second = inspector.CreateSnapshot();

        await Assert.That(first.Hardware.PhysicalCores).IsEqualTo(6);
        await Assert.That(second.Hardware.PhysicalCores).IsEqualTo(6);
        await Assert.That(probe.PhysicalCoreReads).IsEqualTo(1);
        await Assert.That(second.ApplicationInfo.LocalAddresses).IsSameReferenceAs(first.ApplicationInfo.LocalAddresses);
    }

    /// <summary>
    /// 验证探针不可用时硬件指标保持为空而不编造数值
    /// </summary>
    [Test]
    public async Task CreateSnapshot_UnavailableMetricsStayNull()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var probe = new FurionSandboxHostTestProbe();
        var sampler = new FurionSandboxHostMetricsSampler(probe, new FurionSandboxHostTestRuntimeObservation(), time);
        var configuration = new ConfigurationBuilder().Build();
        var inspector = new FurionSandboxHostSystemInspector(
            new FurionSandboxHostTestEnvironment(),
            configuration,
            probe,
            sampler,
            null,
            time);

        var snapshot = inspector.CreateSnapshot();

        await Assert.That(snapshot.Hardware.PhysicalCores).IsNull();
        await Assert.That(snapshot.Hardware.ProcessCount).IsNull();
        await Assert.That(snapshot.Hardware.TotalMemoryBytes).IsNull();
        await Assert.That(snapshot.Hardware.UsedMemoryBytes).IsNull();
        await Assert.That(snapshot.Hardware.AvailableMemoryBytes).IsNull();
        await Assert.That(snapshot.Hardware.MemoryUsagePercent).IsNull();
        await Assert.That(snapshot.Hardware.CpuUsagePercent).IsNull();
        await Assert.That(snapshot.Hardware.Disks.Count).IsEqualTo(0);
        await Assert.That(snapshot.Trend.Samples.Count).IsEqualTo(1);
        await Assert.That(snapshot.Trend.Samples[0].CpuUsagePercent).IsNull();
        await Assert.That(snapshot.Trend.Samples[0].MemoryUsagePercent).IsNull();
        await Assert.That(snapshot.ApplicationInfo.ProcessCpuUsagePercent).IsNull();
        await Assert.That(snapshot.ApplicationInfo.ProcessWorkingSetBytes).IsNull();
        await Assert.That(snapshot.SystemInfo.UptimeSeconds).IsNull();
        await Assert.That(snapshot.SystemInfo.KernelVersion).IsNull();
        await Assert.That(snapshot.SystemInfo.OperatingSystem).IsNotEmpty();
    }

    /// <summary>
    /// 验证监听地址按 urls、ASPNETCORE_URLS 与 Kestrel 端点顺序去重读取
    /// </summary>
    [Test]
    public async Task ListeningAddressResolver_ReadsConfigurationSources()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["urls"] = "http://127.0.0.1:5120; https://localhost:5443",
                ["Kestrel:Endpoints:Http:Url"] = "http://0.0.0.0:8080",
                ["Kestrel:Endpoints:Duplicate:Url"] = "http://127.0.0.1:5120"
            })
            .Build();

        var addresses = FurionSandboxHostListeningAddressResolver.Resolve(configuration, null);

        await Assert.That(addresses).IsEquivalentTo(
            ["http://127.0.0.1:5120", "https://localhost:5443", "http://0.0.0.0:8080"],
            CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证没有 urls 配置时读取 ASPNETCORE_URLS
    /// </summary>
    [Test]
    public async Task ListeningAddressResolver_UsesAspNetCoreUrls()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ASPNETCORE_URLS"] = "http://localhost:6000;http://localhost:6001" })
            .Build();

        var addresses = FurionSandboxHostListeningAddressResolver.Resolve(configuration, null);

        await Assert.That(addresses).IsEquivalentTo(
            ["http://localhost:6000", "http://localhost:6001"],
            CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证监听地址都没有配置时回退到当前请求地址
    /// </summary>
    [Test]
    public async Task ListeningAddressResolver_FallsBackToRequestHost()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("sandbox.example.test:9443");
        var configuration = new ConfigurationBuilder().Build();

        var addresses = FurionSandboxHostListeningAddressResolver.Resolve(configuration, context);

        await Assert.That(addresses).IsEquivalentTo(["https://sandbox.example.test:9443"]);
        await Assert.That(FurionSandboxHostListeningAddressResolver.Resolve(configuration, null).Count).IsEqualTo(0);
    }

    /// <summary>
    /// 验证监听地址解析对空配置抛出参数异常
    /// </summary>
    [Test]
    public async Task ListeningAddressResolver_NullConfigurationThrows()
    {
        await Assert.That(() => FurionSandboxHostListeningAddressResolver.Resolve(null!, null))
            .ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证本机地址过滤环回、链路本地与组播地址
    /// </summary>
    [Test]
    public async Task NetworkInspector_FiltersLoopbackLinkLocalAndMulticast()
    {
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Parse("192.168.1.5"))).IsTrue();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Parse("10.0.0.1"))).IsTrue();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Parse("2001:db8::1"))).IsTrue();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Loopback)).IsFalse();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.IPv6Loopback)).IsFalse();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Parse("169.254.1.1"))).IsFalse();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Parse("224.0.0.1"))).IsFalse();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Parse("fe80::1"))).IsFalse();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Parse("ff02::1"))).IsFalse();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.Any)).IsFalse();
        await Assert.That(FurionSandboxHostNetworkInspector.IsDisplayableAddress(IPAddress.IPv6Any)).IsFalse();
    }
}
