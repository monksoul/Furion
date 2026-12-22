// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Tests;

/// <summary>
/// 进程磁盘 IO 读数器测试
/// </summary>
public sealed class FurionProcessIoProbeTests
{
    /// <summary>
    /// 验证当前进程读取不释放进程句柄
    /// </summary>
    [Test]
    public async Task TryReadCurrentProcess_DoesNotDisposeProcess()
    {
        var probe = new FurionProcessIoProbe();

        var first = probe.TryReadCurrentProcess(out var reading);
        var second = probe.TryReadCurrentProcess(out _);

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsTrue();
        await Assert.That(reading.ReadBytes).IsGreaterThanOrEqualTo(0);
        await Assert.That(reading.WriteBytes).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>
    /// 验证非法进程标识读取失败
    /// </summary>
    [Test]
    public async Task TryRead_InvalidProcessId_ReturnsFalse()
    {
        var probe = new FurionProcessIoProbe();

        await Assert.That(probe.TryRead(0, out _)).IsFalse();
        await Assert.That(probe.TryRead(-1, out _)).IsFalse();
    }
}
