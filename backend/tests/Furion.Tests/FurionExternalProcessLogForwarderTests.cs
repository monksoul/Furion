// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime.ExternalProcess;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 进程型插件输出日志转发器的测试
/// </summary>
public sealed class FurionExternalProcessLogForwarderTests
{
    /// <summary>
    /// 验证子进程日志头只提供级别与事件号，类别固定为本插件输出类别
    /// </summary>
    [Test]
    public async Task Write_ChildLogHeader_UsesFixedPluginCategoryAndChildLevelAndEventId()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("info: Microsoft.Hosting.Lifetime[14]", isError: false);
        forwarder.Write("      Now listening on: http://127.0.0.1:5000", isError: false);
        forwarder.Flush();

        var entry = (await Assert.That(factory.Entries).HasSingleItem())!;
        await Assert.That(entry.Category).IsEqualTo("Furion.ExternalPlugin.demo.Output");
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Information);
        await Assert.That(entry.EventId).IsEqualTo(14);
        await Assert.That(entry.Message).IsEqualTo("Now listening on: http://127.0.0.1:5000");
    }

    /// <summary>
    /// 验证子进程可控类别不能伪造宿主日志类别
    /// </summary>
    [Test]
    public async Task Write_ChildControlledCategory_CannotForgeHostCategory()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("info: Furion.Security[9]", isError: false);
        forwarder.Write("      forged", isError: false);
        forwarder.Flush();

        var entry = (await Assert.That(factory.Entries).HasSingleItem())!;
        await Assert.That(entry.Category).IsEqualTo("Furion.ExternalPlugin.demo.Output");
        await Assert.That(entry.EventId).IsEqualTo(9);
        await Assert.That(entry.Message).IsEqualTo("forged");
    }

    /// <summary>
    /// 验证子进程输出中的控制字符被清洗
    /// </summary>
    [Test]
    public async Task Write_ControlCharacters_AreSanitized()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("plain\u0000\u001b[31mred\rforced", isError: false);
        forwarder.Flush();

        var entry = (await Assert.That(factory.Entries).HasSingleItem())!;
        await Assert.That(entry.Message).Contains("plain");
        await Assert.That(entry.Message.All(static character => character == '\t' || !char.IsControl(character))).IsTrue();
    }

    /// <summary>
    /// 验证持续缩进行达到行数上限后分段输出
    /// </summary>
    [Test]
    public async Task Write_EndlessContinuation_FlushesAtBound()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("info: Demo.Category[7]", isError: false);
        for (var index = 0; index < 600; index++)
        {
            forwarder.Write("      line " + index.ToString(CultureInfo.InvariantCulture), isError: false);
        }

        forwarder.Flush();

        await Assert.That(factory.Entries.Count >= 2).IsTrue();
        await Assert.That(factory.Entries).All(entry => entry.EventId == 7);
        foreach (var entry in factory.Entries)
        {
            await Assert.That(entry.Message.Length <= 64 * 1024).IsTrue().Because("a single aggregated message must stay within the bound");
        }
    }

    /// <summary>
    /// 验证多行日志聚合成一条并保留异常堆栈缩进
    /// </summary>
    [Test]
    public async Task Write_MultilineLog_EmitsSingleMessage()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("fail: Microsoft.AspNetCore.Server.Kestrel[13]", isError: false);
        forwarder.Write("      Connection id \"0HN\" bad request.", isError: false);
        forwarder.Write("      System.InvalidOperationException: boom", isError: false);
        forwarder.Write("         at Demo.Run()", isError: false);
        forwarder.Flush();

        var entry = (await Assert.That(factory.Entries).HasSingleItem())!;
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Error);
        await Assert.That(entry.EventId).IsEqualTo(13);
        await Assert.That(entry.Message).IsEqualTo("Connection id \"0HN\" bad request." + Environment.NewLine +
            "System.InvalidOperationException: boom" + Environment.NewLine +
            "   at Demo.Run()");
    }

    /// <summary>
    /// 验证下一条日志头先刷新上一条日志
    /// </summary>
    [Test]
    public async Task Write_NextHeader_FlushesPreviousEntry()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("info: First[1]", isError: false);
        forwarder.Write("      one", isError: false);
        forwarder.Write("warn: Second[2]", isError: false);
        forwarder.Write("      two", isError: false);
        forwarder.Flush();
        var entries = factory.Entries.ToArray();
        await Assert.That(entries).Count().IsEqualTo(2);
        await Assert.That(entries[0].Category).IsEqualTo("Furion.ExternalPlugin.demo.Output");
        await Assert.That(entries[0].Level).IsEqualTo(LogLevel.Information);
        await Assert.That(entries[0].EventId).IsEqualTo(1);
        await Assert.That(entries[0].Message).IsEqualTo("one");
        await Assert.That(entries[1].Level).IsEqualTo(LogLevel.Warning);
        await Assert.That(entries[1].EventId).IsEqualTo(2);
        await Assert.That(entries[1].Message).IsEqualTo("two");
    }

    /// <summary>
    /// 验证无法识别的标准输出与标准错误分开记录
    /// </summary>
    [Test]
    public async Task Write_PlainOutput_UsesOutputAndStderrCategories()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write("plain stdout", isError: false);
        forwarder.Write("plain stderr", isError: true);
        forwarder.Flush();
        var entries = factory.Entries.ToArray();
        await Assert.That(entries).Count().IsEqualTo(2);
        await Assert.That(entries[0].Category).IsEqualTo("Furion.ExternalPlugin.demo.Output");
        await Assert.That(entries[0].Level).IsEqualTo(LogLevel.Information);
        await Assert.That(entries[0].Message).IsEqualTo("plain stdout");
        await Assert.That(entries[1].Category).IsEqualTo("Furion.ExternalPlugin.demo.Stderr");
        await Assert.That(entries[1].Level).IsEqualTo(LogLevel.Warning);
        await Assert.That(entries[1].Message).IsEqualTo("plain stderr");
    }

    /// <summary>
    /// 验证空输出不产生日志
    /// </summary>
    [Test]
    public async Task Write_Null_DoesNotEmitLog()
    {
        var factory = new RecordingLoggerFactory();
        using var forwarder = new FurionExternalProcessLogForwarder("demo", factory, TimeProvider.System);

        forwarder.Write(null, isError: false);
        forwarder.Flush();

        await Assert.That(factory.Entries).IsEmpty();
    }

    /// <summary>
    /// 记录日志调用的日志工厂
    /// </summary>
    private sealed class RecordingLoggerFactory : ILoggerFactory
    {
        /// <summary>
        /// 已记录的日志
        /// </summary>
        public List<Record> Entries { get; } = [];

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this, categoryName);

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <summary>
        /// 一条已记录的日志
        /// </summary>
        /// <param name="Category">日志类别</param>
        /// <param name="Level">日志级别</param>
        /// <param name="EventId">事件号</param>
        /// <param name="Message">日志正文</param>
        public sealed record Record(string Category, LogLevel Level, int EventId, string Message);

        /// <summary>
        /// 把日志调用写入共享记录列表的记录器
        /// </summary>
        /// <param name="factory">日志工厂</param>
        /// <param name="category">日志类别</param>
        private sealed class RecordingLogger(RecordingLoggerFactory factory, string category) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                factory.Entries.Add(new Record(category, logLevel, eventId.Id, formatter(state, exception)));
            }
        }
    }
}
