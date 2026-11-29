// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Development;

namespace Furion.Tests;

/// <summary>
/// 开发模式插件解析器异常隔离的测试
/// </summary>
/// <remarks>
/// 宿主环境路径读取失败时跳过候选并回退生产路径，不阻断宿主启动。
/// 解析入口兜底隔离未预期异常并回退生产路径。
/// </remarks>
public sealed class FurionDeveloperPluginResolverFaultTests : IDisposable
{
    /// <summary>
    /// 开发模式插件环境变量名
    /// </summary>
    private const string DeveloperPathsVariable = "FURION_DEVELOPER_PLUGINS";

    /// <summary>
    /// 环境变量原值
    /// </summary>
    private readonly string? _environmentBackup;

    /// <summary>
    /// 初始化测试并隔离开发模式插件环境变量
    /// </summary>
    public FurionDeveloperPluginResolverFaultTests()
    {
        _environmentBackup = Environment.GetEnvironmentVariable(DeveloperPathsVariable);
        Environment.SetEnvironmentVariable(DeveloperPathsVariable, null);
    }

    /// <inheritdoc />
    public void Dispose() => Environment.SetEnvironmentVariable(DeveloperPathsVariable, _environmentBackup);

    /// <summary>
    /// 验证约定根目录路径读取失败时跳过并回退生产路径
    /// </summary>
    [Test]
    public async Task Resolve_ContentRootReadFails_ForRootCandidate_SkipsAndFallsBack()
    {
        var logger = new RecordingLogger();
        var resolver = new FurionDeveloperPluginResolver(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { DeveloperDirectory = "plugins", DeveloperScanEnabled = false },
            },
            new ThrowingEnvironment(() => new IOException("The content root is not readable.")),
            logger);

        var resolution = resolver.Resolve();

        await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
        await Assert.That(logger.Entries.Any(entry => entry.Contains("not a valid path", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 验证显式候选目录路径读取失败时跳过并回退生产路径
    /// </summary>
    [Test]
    public async Task Resolve_ContentRootReadFails_ForExplicitCandidate_SkipsAndFallsBack()
    {
        var logger = new RecordingLogger();
        var resolver = new FurionDeveloperPluginResolver(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { DeveloperPaths = ["plugin-a"], DeveloperScanEnabled = false },
            },
            new ThrowingEnvironment(() => new IOException("The content root is not readable.")),
            logger);

        var resolution = resolver.Resolve();

        await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
        await Assert.That(logger.Entries.Any(entry => entry.Contains("not a valid path", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 验证解析入口兜底隔离未预期异常并回退生产路径
    /// </summary>
    [Test]
    public async Task Resolve_UnexpectedContentRootFailure_IsIsolatedAtEntry()
    {
        var logger = new RecordingLogger();
        var resolver = new FurionDeveloperPluginResolver(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { DeveloperDirectory = "plugins", DeveloperScanEnabled = false },
            },
            new ThrowingEnvironment(() => new InvalidOperationException("The content root failed unexpectedly.")),
            logger);

        var resolution = resolver.Resolve();

        await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
        await Assert.That(logger.Entries.Any(entry => entry.Contains("failed unexpectedly", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 验证合法开发插件目录照常解析
    /// </summary>
    [Test]
    public async Task Resolve_LegalExplicitDirectory_ResolvesPlugin()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            TestHelpers.WriteManifest(directory, TestHelpers.Manifest("dev-fault-legal"));
            var resolver = new FurionDeveloperPluginResolver(
                new FurionOptions
                {
                    PluginHost = new FurionPluginHostOptions { DeveloperPaths = [directory], DeveloperScanEnabled = false },
                },
                new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()),
                new RecordingLogger());

            var resolution = resolver.Resolve();

            await Assert.That((await Assert.That(resolution.Plugins).HasSingleItem())!.PluginId).IsEqualTo("dev-fault-legal");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 指定属性读取抛出固定异常的宿主环境
    /// </summary>
    /// <param name="failureFactory">异常工厂</param>
    private sealed class ThrowingEnvironment(Func<Exception> failureFactory) : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Test";

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Tests";

        /// <inheritdoc />
        public string ContentRootPath
        {
            get => throw failureFactory();
            set { }
        }

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>
    /// 记录日志正文的日志记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger<FurionDeveloperPluginResolver>
    {
        /// <summary>
        /// 已记录日志正文
        /// </summary>
        private readonly List<string> _entries = [];

        /// <summary>
        /// 输出同步锁
        /// </summary>
        private readonly Lock _gate = new();

        /// <summary>
        /// 已记录日志正文
        /// </summary>
        public IReadOnlyList<string> Entries
        {
            get
            {
                lock (_gate)
                {
                    return [.. _entries];
                }
            }
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_gate)
            {
                _entries.Add(formatter(state, exception));
            }
        }
    }
}
