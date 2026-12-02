// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 模块装配对象释放语义的测试
/// </summary>
/// <remarks>
/// 应用期结束只释放模块实例与构造缓存，装配快照仍可读取。
/// 装配对象释放后日志工厂才失效。
/// </remarks>
public sealed class FurionModuleCompositionReleaseTests
{
    /// <summary>
    /// 验证释放后快照与日志工厂仍可用，停机释放后工厂才失效
    /// </summary>
    [Test]
    public async Task Release_KeepsRuntimeSnapshotAndLoggerFactoryUsable()
    {
        var loggerFactory = new TrackingLoggerFactory();
        var composition = new FurionModuleComposition(
            new ServiceCollection(),
            new FurionOptions(),
            new ConfigurationBuilder().Build(),
            loggerFactory,
            new FurionModulePlan([], []),
            [],
            new FurionModuleConstructorCache());

        composition.Release();

        await Assert.That(composition.HostModuleTypeNames).IsEmpty();
        await Assert.That(composition.Snapshot.GetModules()).IsEmpty();
        await Assert.That(loggerFactory.Disposed).IsFalse()
            .Because("the runtime snapshot must not read a released seed logger factory");
        await Assert.That(loggerFactory.CreateLogger("probe")).IsNotNull();

        composition.Dispose();

        await Assert.That(loggerFactory.Disposed).IsTrue();
        await Assert.That(() => loggerFactory.CreateLogger("after-dispose")).ThrowsExactly<ObjectDisposedException>();
    }

    /// <summary>
    /// 记录释放状态的测试日志工厂
    /// </summary>
    private sealed class TrackingLoggerFactory : ILoggerFactory
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName)
            => Disposed
                ? throw new ObjectDisposedException(nameof(TrackingLoggerFactory))
                : NullLogger.Instance;

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public void Dispose() => Disposed = true;
    }
}
