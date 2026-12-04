// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 插件日志与宿主文件日志的集成测试
/// </summary>
public sealed class FurionPluginLoggingIntegrationTests
{
    /// <summary>
    /// 验证插件通过 <see cref="ILogger{T}" /> 输出的日志进入宿主注册的文件提供器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginILogger_ReachesHostFileProvider(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var hostLog = Path.Combine(directory, "host.log");
        var hostProvider = new FileProbeLoggerProvider(hostLog);
        try
        {
            var entry = CompilePlugin(directory, "host-file-provider", CreateLoggerPluginSource());
            using var graph = await TestHost.Build(
                configure: services => services.AddLogging(logging => logging.AddProvider(hostProvider)),
                tempDir: directory);
            var record = CreateRecord(directory, entry, "host-file-provider");

            await graph.Host.ActivateAsync(record, cancellationToken);
            try
            {
                await Assert.That(File.Exists(hostLog)).IsTrue();
                var text = await File.ReadAllTextAsync(hostLog, cancellationToken);
                await Assert.That(text).Contains("plugin-ILogger-message");
                await Assert.That(text).Contains("Furion.Plugin.host-file-provider");
            }
            finally
            {
                await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证插件通过原生 <c>AddLogging</c> 注册文件提供器时，宿主和插件都会记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginRegisteredProvider_WritesToHostAndPluginFiles(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var hostLog = Path.Combine(directory, "host.log");
        var pluginLog = Path.Combine(directory, "plugin.log");
        var hostProvider = new FileProbeLoggerProvider(hostLog);
        try
        {
            var source = CreateLoggerPluginSource()
                .Replace("// PLUGIN_PROVIDER_CLASS", CreatePluginFileProviderSource(pluginLog), StringComparison.Ordinal)
                .Replace("// PLUGIN_PROVIDER", $"context.Services.AddLogging(logging => logging.AddProvider(new PluginFileLoggerProvider(@\"{pluginLog}\")));", StringComparison.Ordinal);
            var entry = CompilePlugin(directory, "plugin-provider", source);
            using var graph = await TestHost.Build(
                configure: services => services.AddLogging(logging => logging.AddProvider(hostProvider)),
                tempDir: directory);
            var record = CreateRecord(directory, entry, "plugin-provider");

            await graph.Host.ActivateAsync(record, cancellationToken);
            try
            {
                await Assert.That(File.Exists(hostLog)).IsTrue();
                var hostText = await File.ReadAllTextAsync(hostLog, cancellationToken);
                await Assert.That(hostText).Contains("plugin-ILogger-message");
                await Assert.That(hostText).Contains("Furion.Plugin.plugin-provider");
                await Assert.That(File.Exists(pluginLog)).IsTrue();
                var pluginText = await File.ReadAllTextAsync(pluginLog, cancellationToken);
                await Assert.That(pluginText).Contains("plugin-ILogger-message");
            }
            finally
            {
                await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证插件日志提供器随插件停用移除，且不钉住插件装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginRegisteredProvider_IsRemoved_AndDoesNotPinPluginAlc(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var pluginLog = Path.Combine(directory, "plugin.log");
        try
        {
            var source = CreateLoggerPluginSource()
                .Replace("// PLUGIN_PROVIDER_CLASS", CreatePluginFileProviderSource(pluginLog), StringComparison.Ordinal)
                .Replace("// PLUGIN_PROVIDER", $"context.Services.AddLogging(logging => logging.AddProvider(new PluginFileLoggerProvider(@\"{pluginLog}\")));", StringComparison.Ordinal);
            var entry = CompilePlugin(directory, "plugin-provider-lifecycle", source);
            using var graph = await TestHost.Build(tempDir: directory);
            var record = CreateRecord(directory, entry, "plugin-provider-lifecycle");

            await graph.Host.ActivateAsync(record, cancellationToken);
            await Assert.That(File.Exists(pluginLog)).IsTrue();

            var assemblyReference = await DeactivateAndReferenceAsync(graph.Host, record, cancellationToken);
            for (var attempt = 0; attempt < 6 && assemblyReference.IsAlive; attempt++)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
                TestHelpers.WaitForCollection(assemblyReference);
            }
            await Assert.That(assemblyReference.IsAlive).IsFalse();
            var text = await File.ReadAllTextAsync(pluginLog, cancellationToken);
            await Assert.That(text).Contains("plugin-provider-disposed");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 停用插件并返回插件程序集的弱引用
    /// </summary>
    /// <param name="host">插件运行时宿主</param>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件程序集弱引用</returns>
    private static async Task<WeakReference> DeactivateAndReferenceAsync(FurionPluginRuntimeHost host, FurionPluginRecord record, CancellationToken cancellationToken)
    {
        var assembly = host.GetAssembly(record.PluginId)!;
        await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        return new WeakReference(assembly);
    }

    /// <summary>
    /// 编译测试插件
    /// </summary>
    /// <param name="directory">安装目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="source">插件源码</param>
    /// <returns>入口文件名</returns>
    private static string CompilePlugin(string directory, string pluginId, string source)
    {
        var snippets = Path.Combine(directory, "snippets");
        Directory.CreateDirectory(snippets);
        File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), source);
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), overwrite: true);
        return FurionTestPluginCompiler.Compile(directory, pluginId, ["snippets/**"]);
    }

    /// <summary>
    /// 创建使用注入 <see cref="ILogger{T}" /> 的插件源码
    /// </summary>
    /// <returns>插件源码</returns>
    private static string CreateLoggerPluginSource() => """
        using System;
        using System.IO;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.Logging;

        public sealed class LoggingProbePlugin : IFurionPlugin
        {
            public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
            {
                context.Services.GetRequiredService<LoggingProbeService>().Write();
                return Task.CompletedTask;
            }

            public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }

        public sealed class LoggingProbeService(ILogger<LoggingProbeService> logger)
        {
            public void Write() => logger.LogWarning("plugin-ILogger-message");
        }

        public sealed class LoggingProbeModule : IFurionModule
        {
            public void ConfigureBuilder(FurionModuleBuilderContext context)
            {
                // PLUGIN_PROVIDER
                context.Services.AddSingleton<LoggingProbeService>();
            }

            public void ConfigureApp(FurionModuleAppContext context)
            {
            }
        }

        // PLUGIN_PROVIDER_CLASS
        """;

    /// <summary>
    /// 创建插件侧文件日志提供器源码
    /// </summary>
    /// <param name="path">插件日志路径</param>
    /// <returns>提供器源码</returns>
    private static string CreatePluginFileProviderSource(string path) => $$"""
        public sealed class PluginFileLoggerProvider(string path) : ILoggerProvider
        {
            public ILogger CreateLogger(string categoryName) => new PluginFileLogger(path, categoryName);

            public void Dispose()
            {
                File.AppendAllText(path, "plugin-provider-disposed" + Environment.NewLine);
            }

            private sealed class PluginFileLogger(string path, string category) : ILogger
            {
                public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

                public bool IsEnabled(LogLevel logLevel) => true;

                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                {
                    File.AppendAllText(path, category + ": " + formatter(state, exception) + Environment.NewLine);
                }
            }
        }
        """;

    /// <summary>
    /// 创建插件记录
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <param name="entry">入口文件名</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string installPath, string entry, string pluginId) => new()
    {
        PluginId = pluginId,
        Manifest = TestHelpers.Manifest(pluginId),
        State = FurionPluginState.Enabled,
        InstallPath = installPath,
        InstalledAtUtc = DateTimeOffset.UtcNow,
        Entry = entry
    };

    /// <summary>
    /// 同步写文件的测试日志提供器
    /// </summary>
    /// <param name="path">文件路径</param>
    private sealed class FileProbeLoggerProvider(string path) : ILoggerProvider
    {
        /// <summary>
        /// 文件写入锁
        /// </summary>
        private readonly Lock _gate = new();

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new FileProbeLogger(path, categoryName, _gate);

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <summary>
        /// 同步写文件的测试日志记录器
        /// </summary>
        /// <param name="path">文件路径</param>
        /// <param name="category">日志类别</param>
        /// <param name="gate">文件写入锁</param>
        private sealed class FileProbeLogger(string path, string category, Lock gate) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (gate)
                {
                    File.AppendAllText(path, category + ": " + formatter(state, exception) + Environment.NewLine);
                }
            }
        }
    }
}
