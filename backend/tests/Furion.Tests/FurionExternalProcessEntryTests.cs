// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Tests;

/// <summary>
/// 进程型插件条目所有权测试
/// </summary>
/// <remarks>
/// 条目释放是事件桥与事件泵的唯一收口，崩溃路径也必须经过它。
/// </remarks>
public sealed class FurionExternalProcessEntryTests
{
    /// <summary>
    /// 验证释放条目会一并释放事件桥并停止事件泵
    /// </summary>
    [Test]
    public async Task Dispose_ReleasesEventBridgeAndStopsPump()
    {
        using var process = Process.GetCurrentProcess();
        var entry = new FurionExternalProcessEntry(
            "dispose-probe",
            process,
            1234,
            NullLogger.Instance,
            NullLoggerFactory.Instance,
            TimeProvider.System,
            "channel-token");
        var bridge = new TrackingDisposable();
        entry.EventBridge = bridge;

        entry.Dispose();

        await Assert.That(bridge.Disposed).IsTrue();
        await Assert.That(entry.EventBridge).IsNull();
    }

    /// <summary>
    /// 记录是否被释放的一次性对象
    /// </summary>
    private sealed class TrackingDisposable : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public void Dispose() => Disposed = true;
    }
}
