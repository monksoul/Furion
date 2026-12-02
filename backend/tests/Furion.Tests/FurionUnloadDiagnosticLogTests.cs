// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 卸载诊断日志措辞测试
/// </summary>
/// <remarks>
/// 装载上下文的 <c>Unloading</c> 事件只表示请求卸载，日志不得写成已回收。
/// </remarks>
public sealed class FurionUnloadDiagnosticLogTests
{
    /// <summary>
    /// 验证请求卸载的日志不声称已回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UnloadRequest_Log_DoesNotClaimReclaimed(CancellationToken cancellationToken)
    {
        using var graph = await HostGraph.Build();
        var directory = CreatePluginDirectory();
        try
        {
            var capture = new CapturingLoggerFactory();
            var host = new FurionPluginRuntimeHost(
                graph.Root,
                graph.Cross,
                graph.Bus,
                graph.Root.GetRequiredService<IFurionPluginIdentityProvider>(),
                capture,
                graph.Root.GetRequiredService<FurionOptions>(),
                graph.Hub);
            var record = new FurionPluginRecord
            {
                PluginId = "unload-log-probe",
                Manifest = TestHelpers.Manifest("unload-log-probe"),
                State = FurionPluginState.Enabled,
                InstallPath = directory,
                InstalledAtUtc = DateTimeOffset.UtcNow,
                Entry = "Furion.TestPlugin.dll"
            };

            await host.ActivateAsync(record, cancellationToken);
            await host.DeactivateAsync(record, cancellationToken: cancellationToken);

            await Assert.That(capture.Messages.Any(message => message.Contains("load context unloaded", StringComparison.Ordinal))).IsFalse();
            await Assert.That(capture.Messages.Any(message => message.Contains("unload requested", StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 准备插件安装目录
    /// </summary>
    /// <returns>临时目录</returns>
    private static string CreatePluginDirectory()
    {
        var directory = TestHelpers.CreateTempDirectory();
        foreach (var file in new[] { "Furion.TestPlugin.dll", "Furion.TestPlugin.deps.json", "Furion.TestPlugin.Dependency.dll" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(directory, file));
        }

        return directory;
    }

    /// <summary>
    /// 记录全部日志消息的日志工厂
    /// </summary>
    private sealed class CapturingLoggerFactory : ILoggerFactory
    {
        /// <summary>
        /// 已记录的消息
        /// </summary>
        public ConcurrentQueue<string> Messages { get; } = new();

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages);

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <summary>
        /// 把消息写入队列的日志记录器
        /// </summary>
        /// <param name="messages">消息队列</param>
        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                messages.Enqueue(formatter(state, exception));
        }
    }
}
