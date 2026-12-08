// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.ModuleFixtures;
using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 模块装配期日志去向的测试
/// </summary>
/// <remarks>
/// 服务期日志必须走宿主构建器上登记的日志提供程序。
/// </remarks>
public sealed class FurionModuleAssemblyLoggingTests
{
    /// <summary>
    /// 验证服务期错误日志进入宿主日志工厂
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ServicePhaseLogs_ReachHostLoggerFactory(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var provider = new RecordingLoggerProvider();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = ["--" + ModuleFixtureKeys.FailModule + "=" + nameof(ThrowingModule)]
        });
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        builder.Logging.AddProvider(provider);

        FurionModuleException? failure = null;
        try
        {
            _ = builder.AddFurion(options => options.Modules.Assemblies = [typeof(ThrowingModule).Assembly.GetName().Name!]);
        }
        catch (FurionModuleException exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(provider.Entries).Contains(entry => entry.Category == FurionLogCategories.Modules)
            .Because("service-phase module logs must flow through the host logging registration.");
    }

    /// <summary>
    /// 验证 AddFurion 之后配置的日志提供程序对装配期日志可见
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoggingConfiguredAfterAddFurion_IsVisibleDuringAssembly(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        var seed = new FurionModuleSeed(builder);
        var provider = new RecordingLoggerProvider();
        builder.Logging.AddProvider(provider);

        seed.Loggers.CreateLogger(FurionLogCategories.Modules).LogInformation("assembly-phase-log");

        await Assert.That(provider.Entries).Contains(entry => entry.Message == "assembly-phase-log")
            .Because("the seed logger factory must forward to the host logging registration, including providers added after AddFurion.");
        seed.Dispose();
    }

    /// <summary>
    /// 验证释放种子不释放宿主提供的日志提供程序实例
    /// </summary>
    [Test]
    public async Task Dispose_DoesNotDisposeSharedHostProvider()
    {
        var provider = new SharedTrackingLoggerProvider();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(provider);
        var seed = new FurionModuleSeed(builder);

        seed.Loggers.CreateLogger("dispose-test").LogInformation("force fallback");
        seed.Dispose();

        await Assert.That(SharedTrackingLoggerProvider.DisposeCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证释放种子会释放后备日志容器创建的提供程序
    /// </summary>
    [Test]
    public async Task Dispose_DisposesOwnedFallbackProvider()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<ILoggerProvider, OwnedTrackingLoggerProvider>();
        var seed = new FurionModuleSeed(builder);

        seed.Loggers.CreateLogger("dispose-test").LogInformation("force fallback");
        seed.Dispose();

        await Assert.That(OwnedTrackingLoggerProvider.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 记录释放次数的共享日志提供程序
    /// </summary>
    private sealed class SharedTrackingLoggerProvider : ILoggerProvider
    {
        /// <summary>
        /// 释放次数
        /// </summary>
        public static int DisposeCount;

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => NullLogger.Instance;

        /// <inheritdoc />
        public void Dispose() => Interlocked.Increment(ref DisposeCount);
    }

    /// <summary>
    /// 记录释放次数的后备日志提供程序
    /// </summary>
    private sealed class OwnedTrackingLoggerProvider : ILoggerProvider
    {
        /// <summary>
        /// 释放次数
        /// </summary>
        public static int DisposeCount;

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => NullLogger.Instance;

        /// <inheritdoc />
        public void Dispose() => Interlocked.Increment(ref DisposeCount);
    }

    /// <summary>
    /// 记录日志类别与正文的日志提供程序
    /// </summary>
    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        /// <summary>
        /// 已记录的日志
        /// </summary>
        public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this, categoryName);

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <summary>
        /// 把日志写入共享记录的记录器
        /// </summary>
        /// <param name="provider">所属提供程序</param>
        /// <param name="category">日志类别</param>
        private sealed class RecordingLogger(RecordingLoggerProvider provider, string category) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                provider.Entries.Enqueue((category, logLevel, formatter(state, exception)));
            }
        }
    }
}
