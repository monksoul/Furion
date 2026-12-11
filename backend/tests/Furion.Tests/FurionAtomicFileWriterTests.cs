// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 原子写入清理临时文件的测试
/// </summary>
/// <remarks>
/// 陈旧判断必须取自注入时钟，与文件系统写入时刻无关。
/// </remarks>
public sealed class FurionAtomicFileWriterTests
{
    /// <summary>
    /// 验证陈旧清理使用注入时钟而不是系统时钟
    /// </summary>
    [Test]
    public async Task StaleCleanup_UsesInjectedTimeProvider()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var staleFile = Path.Combine(directory, "sample.tmp");
        await File.WriteAllTextAsync(staleFile, "temp");
        var writtenAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(staleFile, writtenAt);
        var clock = new FakeTimeProvider(new DateTimeOffset(writtenAt, TimeSpan.Zero));

        FurionAtomicFileWriter.CleanStaleTemporaryFiles(directory, TimeSpan.FromMinutes(10), clock, NullLogger.Instance);
        await Assert.That(File.Exists(staleFile)).IsTrue()
            .Because("the injected clock is at the file write time, so the file is not stale yet");

        clock.Advance(TimeSpan.FromHours(1));
        FurionAtomicFileWriter.CleanStaleTemporaryFiles(directory, TimeSpan.FromMinutes(10), clock, NullLogger.Instance);
        await Assert.That(File.Exists(staleFile)).IsFalse()
            .Because("one hour past the injected clock makes the file stale");

        TestHelpers.TryDeleteDirectory(directory, wait: true);
    }
}
