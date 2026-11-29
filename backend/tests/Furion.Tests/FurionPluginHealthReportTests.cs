// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Tests;

/// <summary>
/// 插件健康报告边界复制测试
/// </summary>
/// <remarks>
/// 插件提供的检查项集合与数据字典必须在宿主侧复制，报告不得保留插件定义集合类型的引用。
/// 报告本体用原生模型承载。
/// 同时固定改名不改变条目与标签表达内置检查两条口径。
/// </remarks>
public sealed class FurionPluginHealthReportTests
{
    /// <summary>
    /// 验证报告复制检查项集合与附加数据
    /// </summary>
    [Test]
    public async Task Report_CopiesPluginCollections()
    {
        var data = new Dictionary<string, object> { ["key"] = "value" };
        var checks = new Dictionary<string, HealthReportEntry>(StringComparer.Ordinal)
        {
            ["probe"] = new(HealthStatus.Healthy, description: null, TimeSpan.Zero, exception: null, data),
        };
        var native = new HealthReport(checks, TimeSpan.Zero);

        var report = new FurionPluginHealthReport("demo", DateTimeOffset.UnixEpoch, native);
        checks.Clear();
        data["key"] = "mutated";

        await Assert.That(report.PluginId).IsEqualTo("demo");
        await Assert.That(report.CheckedAtUtc).IsEqualTo(DateTimeOffset.UnixEpoch);
        await Assert.That(report.Report).IsSameReferenceAs(native);
    }

    /// <summary>
    /// 验证检查项名称即原生条目键，内置检查靠标签区分
    /// </summary>
    [Test]
    public async Task Report_EntriesCarryKernelTag()
    {
        var entries = new Dictionary<string, HealthReportEntry>(StringComparer.Ordinal)
        {
            ["kernel-watchdog"] = new(HealthStatus.Healthy, null, TimeSpan.Zero, null, null, [FurionPluginHealthReport.KernelTag]),
            ["demo/Self"] = new(HealthStatus.Degraded, "slow", TimeSpan.FromMilliseconds(5), null, null),
        };

        var report = new FurionPluginHealthReport("demo", DateTimeOffset.UnixEpoch, new HealthReport(entries, TimeSpan.FromMilliseconds(5)));

        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Degraded);
        await Assert.That(report.Report.Entries["kernel-watchdog"].Tags).Contains(FurionPluginHealthReport.KernelTag);
        await Assert.That(report.Report.Entries["demo/Self"].Tags).DoesNotContain(FurionPluginHealthReport.KernelTag);
        await Assert.That(report.Report.Entries["demo/Self"].Description).IsEqualTo("slow");
    }

    /// <summary>
    /// 验证空标识与空报告被拒绝
    /// </summary>
    [Test]
    public async Task Report_RejectsBlankPluginIdAndNullReport()
    {
        var empty = new HealthReport(new Dictionary<string, HealthReportEntry>(StringComparer.Ordinal), TimeSpan.Zero);
        await Assert.That(() => new FurionPluginHealthReport("  ", DateTimeOffset.UnixEpoch, empty)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionPluginHealthReport("demo", DateTimeOffset.UnixEpoch, null!)).ThrowsExactly<ArgumentNullException>();
    }
}
