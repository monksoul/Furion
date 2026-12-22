// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Tests;

/// <summary>
/// 进程运行信息查询面的测试
/// </summary>
public sealed class FurionExternalProcessRuntimeTests
{
    /// <summary>
    /// 验证首次读取不带 CPU 使用率与磁盘 IO 速率
    /// </summary>
    [Test]
    public async Task Get_FirstRead_HasNoRates()
    {
        var observation = new FurionProcessRuntimeObservation(new StubIoProbe());

        var runtime = observation.Get(Environment.ProcessId);

        await Assert.That(runtime).IsNotNull();
        await Assert.That(runtime!.ProcessId).IsEqualTo(Environment.ProcessId);
        await Assert.That(runtime.CpuUsagePercent).IsNull();
        await Assert.That(runtime.DiskReadBytesPerSecond).IsNull();
        await Assert.That(runtime.WorkingSetBytes).IsGreaterThan(0);
    }

    /// <summary>
    /// 验证第二次读取给出 CPU 使用率与磁盘 IO 速率
    /// </summary>
    [Test]
    public async Task Get_SecondRead_HasRates()
    {
        var probe = new StubIoProbe();
        var observation = new FurionProcessRuntimeObservation(probe);
        _ = observation.Get(Environment.ProcessId);

        probe.Reading = new FurionProcessIoReading(20 * 1024 * 1024, 5 * 1024 * 1024);
        var runtime = observation.Get(Environment.ProcessId);

        await Assert.That(runtime).IsNotNull();
        await Assert.That(runtime!.CpuUsagePercent).IsNotNull();
        await Assert.That(runtime.CpuUsagePercent!.Value).IsGreaterThanOrEqualTo(0d);
        await Assert.That(runtime.CpuUsagePercent.Value).IsLessThanOrEqualTo(100d);
        await Assert.That(runtime.DiskReadBytesPerSecond).IsNotNull();
        await Assert.That(runtime.DiskWriteBytesPerSecond).IsNotNull();
    }

    /// <summary>
    /// 验证进程标识不合法时返回空
    /// </summary>
    [Test]
    public async Task Get_InvalidProcessId_ReturnsNull()
    {
        var observation = new FurionProcessRuntimeObservation(new StubIoProbe());

        await Assert.That(observation.Get(0)).IsNull();
        await Assert.That(observation.Get(-1)).IsNull();
    }

    /// <summary>
    /// 验证未登记的插件读取不到运行信息
    /// </summary>
    [Test]
    public async Task GetProcessRuntime_UnknownPlugin_ReturnsNull()
    {
        using var host = new FurionExternalProcessHost(
            new FakeEnvironment(),
            new FurionOptions(),
            NullLoggerFactory.Instance,
            NullLogger<FurionExternalProcessHost>.Instance,
            eventBus: null,
            timeProvider: null,
            runtimeObservation: new FurionProcessRuntimeObservation(new StubIoProbe()));

        await Assert.That(host.GetProcessRuntime("missing-plugin")).IsNull();
    }

    /// <summary>
    /// 测试用进程磁盘 IO 读数面桩
    /// </summary>
    private sealed class StubIoProbe : IFurionProcessIoObservation
    {
        /// <summary>
        /// 累计读数
        /// </summary>
        public FurionProcessIoReading Reading { get; set; }

        /// <inheritdoc />
        public bool TryRead(int processId, out FurionProcessIoReading reading)
        {
            reading = Reading;
            return true;
        }

        /// <inheritdoc />
        public bool TryReadCurrentProcess(out FurionProcessIoReading reading) => TryRead(Environment.ProcessId, out reading);
    }

    /// <summary>
    /// 测试用宿主环境假实现
    /// </summary>
    private sealed class FakeEnvironment : IHostEnvironment
    {
        /// <inheritdoc />
        public string ApplicationName { get; set; } = "tests";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "furion-external-runtime-tests-" + Guid.NewGuid().ToString("N"));

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Testing";
    }
}
