// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 启动恢复批量写入的测试
/// </summary>
/// <remarks>
/// 全部落盘条目一次恢复，只触发一次重载。
/// 逐键变更记调试日志，不按信息级逐条输出。
/// </remarks>
public sealed class FurionConfigurationRestoreTests
{
    /// <summary>
    /// 验证恢复多个键只触发一次重载
    /// </summary>
    [Test]
    public async Task Restore_MultipleKeys_TriggersSingleReload()
    {
        var provider = new FurionConfigurationProvider();
        var logger = new RecordingLogger();
        provider.UseLogger(logger);
        var store = new FixedStore(
        [
            new FurionConfigurationStoredEntry("Furion:Plugins:demo:A", "1", false),
            new FurionConfigurationStoredEntry("Furion:Plugins:demo:B", "2", false),
            new FurionConfigurationStoredEntry("Furion:Plugins:demo:Secret", "hidden", true)
        ]);
        var reloads = 0;
        using var registration = ChangeToken.OnChange(provider.GetReloadToken, () => Interlocked.Increment(ref reloads));

        FurionConfigurationModule.Restore(provider, store);

        await Assert.That(reloads).IsEqualTo(1);
        await Assert.That(provider.TryGet("Furion:Plugins:demo:A", out var a)).IsTrue();
        await Assert.That(a).IsEqualTo("1");
        await Assert.That(provider.TryGet("Furion:Plugins:demo:B", out var b)).IsTrue();
        await Assert.That(b).IsEqualTo("2");
        await Assert.That(provider.IsMarkedSecret("Furion:Plugins:demo:Secret")).IsTrue();
        await Assert.That(logger.InformationLines).HasSingleItem();
        await Assert.That(logger.InformationLines[0]).Contains("Restored 3");
        await Assert.That(logger.DebugLines).Count().IsEqualTo(3);
    }

    /// <summary>
    /// 验证空副本不触发重载
    /// </summary>
    [Test]
    public async Task Restore_EmptyStore_DoesNotReload()
    {
        var provider = new FurionConfigurationProvider();
        var reloads = 0;
        using var registration = ChangeToken.OnChange(provider.GetReloadToken, () => Interlocked.Increment(ref reloads));

        FurionConfigurationModule.Restore(provider, new FixedStore([]));

        await Assert.That(reloads).IsEqualTo(0);
    }

    /// <summary>
    /// 验证损坏快照整份拒绝并让启动失败
    /// </summary>
    [Test]
    public async Task Restore_CorruptEntry_RejectsWholeSnapshotAndFailsStartup()
    {
        var provider = new FurionConfigurationProvider();
        var logger = new RecordingLogger();
        provider.UseLogger(logger);
        var store = new FixedStore(
        [
            new FurionConfigurationStoredEntry("Furion:Plugins:demo:Valid", "1", false),
            new FurionConfigurationStoredEntry(":bad-key", "x", false)
        ]);

        _ = await Assert.That(() => FurionConfigurationModule.Restore(provider, store, logger)).ThrowsExactly<FurionConfigurationException>();

        await Assert.That(provider.TryGet("Furion:Plugins:demo:Valid", out _)).IsFalse();
        await Assert.That(logger.ErrorLines).HasSingleItem();
        await Assert.That(logger.ErrorLines[0]).Contains("fix or remove the snapshot");
    }

    /// <summary>
    /// 返回固定条目集合的测试存储
    /// </summary>
    /// <param name="entries">读取时返回的条目</param>
    private sealed class FixedStore(IReadOnlyList<FurionConfigurationStoredEntry> entries) : IFurionConfigurationStore
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionConfigurationStoredEntry> Load() => entries;

        /// <inheritdoc />
        public void Save(IReadOnlyList<FurionConfigurationStoredEntry> entries, long generation)
        {
        }
    }

    /// <summary>
    /// 按级别收集日志文本的测试记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 信息级日志文本
        /// </summary>
        public List<string> InformationLines { get; } = [];

        /// <summary>
        /// 调试级日志文本
        /// </summary>
        public List<string> DebugLines { get; } = [];

        /// <summary>
        /// 错误级日志文本
        /// </summary>
        public List<string> ErrorLines { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (logLevel == LogLevel.Information)
            {
                InformationLines.Add(message);
            }
            else if (logLevel == LogLevel.Debug)
            {
                DebugLines.Add(message);
            }
            else if (logLevel == LogLevel.Error)
            {
                ErrorLines.Add(message);
            }
        }
    }
}
