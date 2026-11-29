// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 启动通知收集器的清洗与限流测试
/// </summary>
/// <remarks>
/// 通知行由插件提供，写进宿主启动横幅前必须清洗控制字符并限长。
/// 否则插件可以伪造横幅行或刷屏。
/// </remarks>
public sealed class FurionStartupNoticeCollectorTests
{
    /// <summary>
    /// 验证控制字符被清洗且可见文本保留
    /// </summary>
    [Test]
    public async Task Collect_ControlCharacters_AreSanitized()
    {
        var collector = new FurionStartupNoticeCollector();

        collector.Collect("demo", ["控制\u0000字符\r\n\u001B[31m红字"]);

        var snapshot = collector.Snapshot();
        await Assert.That(snapshot).HasSingleItem();
        await Assert.That(snapshot[0].PluginId).IsEqualTo("demo");
        await Assert.That(snapshot[0].Text).DoesNotContain("\u0000");
        await Assert.That(snapshot[0].Text).DoesNotContain("\r");
        await Assert.That(snapshot[0].Text).DoesNotContain("\n");
        await Assert.That(snapshot[0].Text).DoesNotContain("\u001B");
        await Assert.That(snapshot[0].Text).Contains("红字");
    }

    /// <summary>
    /// 验证超长通知被限长
    /// </summary>
    [Test]
    public async Task Collect_OverlongNotice_IsTruncated()
    {
        var collector = new FurionStartupNoticeCollector();

        collector.Collect("demo", [new string('长', 5000)]);

        var snapshot = collector.Snapshot();
        await Assert.That(snapshot).HasSingleItem();
        await Assert.That(snapshot[0].Text.Length).IsLessThanOrEqualTo(512);
    }

    /// <summary>
    /// 验证清洗后为空的条目被丢弃
    /// </summary>
    [Test]
    public async Task Collect_OnlyControlCharacters_IsDropped()
    {
        var collector = new FurionStartupNoticeCollector();

        collector.Collect("demo", ["\u0000\u0001\r\n"]);

        await Assert.That(collector.Snapshot()).IsEmpty();
    }
}
