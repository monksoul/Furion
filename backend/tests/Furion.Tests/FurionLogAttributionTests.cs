// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Tests;

/// <summary>
/// 日志按插件归属的测试
/// </summary>
/// <remarks>
/// 插件专属类别与环境插件上下文都能把日志归属到对应插件。
/// </remarks>
public sealed class FurionLogAttributionTests
{
    /// <summary>
    /// 验证插件专属类别写出的日志归属到这个插件
    /// </summary>
    [Test]
    public async Task Log_WithPluginCategory_IsAttributedToPlugin()
    {
        var buffer = new FurionLogBuffer(16);
        using var provider = new FurionBufferLoggerProvider(buffer);
        var logger = provider.CreateLogger(FurionLogCategories.ForPlugin("my-plugin"));

        logger.LogInformation("hello from plugin");

        var record = await WaitForRecordAsync(buffer, "hello from plugin");
        await Assert.That(record.PluginId).IsEqualTo("my-plugin");
    }

    /// <summary>
    /// 验证插件日志提供器与宿主工厂隔离
    /// </summary>
    [Test]
    public async Task PluginLoggerFactory_AddProvider_IsIsolatedFromHostFactory()
    {
        var hostProvider = new CollectingLoggerProvider();
        var pluginProvider = new CollectingLoggerProvider();
        using var hostFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(hostProvider));
        using (var pluginFactory = new FurionPluginLoggerFactory("isolated-plugin", hostFactory))
        {
            pluginFactory.AddProvider(pluginProvider);
            pluginFactory.CreateLogger("Plugin.Category").LogInformation("plugin-only-message");
            pluginFactory.CreateLogger("Plugin.Category").LogDebug("plugin-debug-message");
            hostFactory.CreateLogger("Host.Category").LogInformation("host-only-message");

            await Assert.That(pluginProvider.Messages).Contains("plugin-only-message");
            await Assert.That(pluginProvider.Messages).Contains("plugin-debug-message")
                .Because("plugin-local filtering must not drop debug logs that the host pipeline allows.");
            await Assert.That(pluginProvider.Messages).DoesNotContain("host-only-message");
            await Assert.That(hostProvider.Messages).Contains("host-only-message");
            await Assert.That(hostProvider.Messages).Contains("plugin-debug-message");
            await Assert.That(hostProvider.Messages).Contains("plugin-only-message")
                .Because("plugin logs are forwarded to the host pipeline with an attribution prefix.");
            await Assert.That(pluginProvider.Categories).Contains("Furion.Plugin.isolated-plugin.Plugin.Category")
                .Because("plugin-local providers must keep receiving the same prefixed category as before isolation.");
            await Assert.That(hostProvider.Categories).Contains("Furion.Plugin.isolated-plugin.Plugin.Category")
                .Because("the attribution prefix must be added exactly once and must not be duplicated.");
        }

        await Assert.That(pluginProvider.Disposed).IsTrue();
        await Assert.That(hostProvider.Disposed).IsFalse();
    }

    /// <summary>
    /// 验证环境插件上下文里写出的日志归属到这个插件
    /// </summary>
    [Test]
    public async Task Log_InsideAmbientContext_IsAttributedToPlugin()
    {
        var buffer = new FurionLogBuffer(16);
        using var provider = new FurionBufferLoggerProvider(buffer);
        var logger = provider.CreateLogger("Some.Plugin.Type");

        FurionAmbientPluginContext.Run("other-plugin", () => logger.LogInformation("ambient log"));

        var record = await WaitForRecordAsync(buffer, "ambient log");
        await Assert.That(record.PluginId).IsEqualTo("other-plugin");
    }

    /// <summary>
    /// 验证插件日志工厂在后台线程写日志时仍归属到插件
    /// </summary>
    [Test]
    public async Task PluginBackgroundThreadLog_CarriesPluginId()
    {
        var buffer = new FurionLogBuffer(16);
        using var provider = new FurionBufferLoggerProvider(buffer);
        using var hostFactory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        using var pluginFactory = new FurionPluginLoggerFactory("background-plugin", hostFactory);
        var logger = pluginFactory.CreateLogger("Background.Worker");
        var thread = new Thread(() => logger.LogInformation("background log"))
        {
            IsBackground = true
        };

        thread.Start();
        var joined = thread.Join(TimeSpan.FromSeconds(5));
        await Assert.That(joined).IsTrue().Because("the background logging thread must finish within the bound.");

        var record = await WaitForRecordAsync(buffer, "background log");
        await Assert.That(record.PluginId).IsEqualTo("background-plugin");
    }

    /// <summary>
    /// 验证进程插件转发的日志归属到这个插件
    /// </summary>
    [Test]
    public async Task ExternalProcessForwardedLog_IsAttributedToPlugin()
    {
        var buffer = new FurionLogBuffer(16);
        using var provider = new FurionBufferLoggerProvider(buffer);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("plain stdout", isError: false);
        forwarder.Flush();

        var record = await WaitForRecordAsync(buffer, "plain stdout");
        await Assert.That(record.PluginId).IsEqualTo("demo")
            .Because("a forwarded external-process log must be attributed to its plugin through the shared category prefix.");
        await Assert.That(record.Category).IsEqualTo("Furion.Plugin.demo.Output");
    }

    /// <summary>
    /// 等待指定消息的日志进入缓冲
    /// </summary>
    /// <param name="buffer">日志缓冲</param>
    /// <param name="search">要查找的消息片段</param>
    /// <returns>匹配的日志记录</returns>
    /// <exception cref="TimeoutException">5 秒内没有匹配的日志进入缓冲时抛出</exception>
    private static async Task<FurionLogRecord> WaitForRecordAsync(FurionLogBuffer buffer, string search)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var page = buffer.Query(null, null, search, 1, 10);
            if (page.Items.Count > 0)
            {
                return page.Items[0];
            }

            await Task.Delay(10).ConfigureAwait(false);
        }

        throw new TimeoutException($"The log record '{search}' was not written to the buffer in time.");
    }

    /// <summary>
    /// 收集日志并记录是否已释放的测试提供器
    /// </summary>
    private sealed class CollectingLoggerProvider : ILoggerProvider
    {
        /// <summary>
        /// 收到的日志消息
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <summary>
        /// 收到的日志类别
        /// </summary>
        public List<string> Categories { get; } = [];

        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new CollectingLogger(this, categoryName);

        /// <inheritdoc />
        public void Dispose() => Disposed = true;

        /// <summary>
        /// 把日志消息存进列表的记录器
        /// </summary>
        /// <param name="owner">日志提供器</param>
        /// <param name="categoryName">日志类别</param>
        private sealed class CollectingLogger(CollectingLoggerProvider owner, string categoryName) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                owner.Messages.Add(formatter(state, exception));
                owner.Categories.Add(categoryName);
            }
        }
    }
}
