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
}
