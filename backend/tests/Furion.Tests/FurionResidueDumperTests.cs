// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;

namespace Furion.Tests;

/// <summary>
/// 残留诊断转储入口的失败闭合测试
/// </summary>
/// <remarks>
/// 非转储文件或损坏转储不能被当成零残留。
/// 诊断必须抛出失败而不是返回干净结果。
/// </remarks>
public sealed class FurionResidueDumperTests
{
    /// <summary>
    /// 验证空转储与缺失转储都失败闭合
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AnalyzeDump_EmptyOrMissing_FailsClosed(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var empty = Path.Combine(directory, "empty.dmp");
        File.WriteAllBytes(empty, []);
        try
        {
            var emptyFinding = FurionResidueDumper.AnalyzeDump(empty, maxContexts: 1, cancellationToken: cancellationToken);
            await Assert.That(emptyFinding.Verdict).IsEqualTo(FurionResidueVerdict.Failed);
            await Assert.That(emptyFinding.FailureReason).Contains("empty").WithComparison(StringComparison.OrdinalIgnoreCase);

            var missingFinding = FurionResidueDumper.AnalyzeDump(Path.Combine(directory, "missing.dmp"), maxContexts: 1, cancellationToken: cancellationToken);
            await Assert.That(missingFinding.Verdict).IsEqualTo(FurionResidueVerdict.Failed);
            await Assert.That(missingFinding.FailureReason).Contains("does not exist").WithComparison(StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证运行时强句柄直接指向装载上下文时给出重启建议
    /// </summary>
    [Test]
    public async Task ClassifyPath_RuntimeStrongHandleOnLoadContext_ReportsRestartAdvice()
    {
        var causes = FurionResidueDumper.ClassifyPath("StrongHandle Furion.Plugins.Loading.FurionPluginLoadContext");

        var cause = (await Assert.That(causes).HasSingleItem(entry => entry.Cause.Contains("strong handle", StringComparison.OrdinalIgnoreCase)))!;
        await Assert.That(cause.Fix).Contains("restart").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证强句柄后面还有引用链时不误判成运行时直接持有
    /// </summary>
    [Test]
    public async Task ClassifyPath_StrongHandleWithIntermediateChain_DoesNotReportDirectHandle()
    {
        var causes = FurionResidueDumper.ClassifyPath("StrongHandle System.Object Furion.Plugins.Loading.FurionPluginLoadContext");

        await Assert.That(causes.Any(entry => entry.Cause.Contains("strong handle", StringComparison.OrdinalIgnoreCase))).IsFalse();
    }

    /// <summary>
    /// 验证堆栈符号缓存根因给出重启建议且不引用运行时锚点
    /// </summary>
    [Test]
    public async Task ClassifyPath_StackTraceSymbolsCache_ReportsRestartAdvice()
    {
        var causes = FurionResidueDumper.ClassifyPath("System.Diagnostics.StackFrameHelper s_stackTraceSymbolsCache static");

        var cause = (await Assert.That(causes).HasSingleItem(entry => entry.Cause.Contains("stack-trace symbol cache", StringComparison.OrdinalIgnoreCase)))!;
        await Assert.That(cause.Fix).Contains("restart").WithComparison(StringComparison.OrdinalIgnoreCase);
        await Assert.That(cause.Fix).DoesNotContain("runtime anchor").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证已知静态根因报告对应原因与建议
    /// </summary>
    /// <param name="stack">堆栈描述</param>
    /// <param name="causeText">期望的根因片段</param>
    /// <param name="fixText">期望的建议片段</param>
    [Test]
    [Arguments("System.Diagnostics.Tracing.EventListener s_Listeners static", "event listener or event source table", "event-listeners anchor")]
    [Arguments("MeterListener s_allStartedListeners InstrumentPublished", "diagnostics listener list", "diagnostics-listeners anchor")]
    [Arguments("System.Linq.Expressions.Expression+CacheDict static field", "expression tree cache", "restart the host")]
    [Arguments("System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver static", "serializer metadata cache", "json cache anchor")]
    public async Task ClassifyPath_KnownRoots_ReportCauseAndFix(string stack, string causeText, string fixText)
    {
        var causes = FurionResidueDumper.ClassifyPath(stack);

        var cause = (await Assert.That(causes).HasSingleItem(entry => entry.Cause.Contains(causeText, StringComparison.OrdinalIgnoreCase)))!;
        await Assert.That(cause.Fix).Contains(fixText).WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证 Json.NET 缓存根因指向 jsonnet 锚点
    /// </summary>
    [Test]
    public async Task ClassifyPath_JsonNetCache_ReportsNoAnchorGuidance()
    {
        var causes = FurionResidueDumper.ClassifyPath("Newtonsoft.Json.Serialization.DefaultSerializationBinder static");

        var cause = (await Assert.That(causes).HasSingleItem(entry => entry.Cause.Contains("serializer metadata cache", StringComparison.OrdinalIgnoreCase)))!;
        await Assert.That(cause.Cause).Contains("serializer metadata cache").WithComparison(StringComparison.OrdinalIgnoreCase);
        await Assert.That(cause.Fix).Contains("jsonnet anchor").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证同一条根因在多次命中时只报告一次
    /// </summary>
    [Test]
    public async Task ClassifyPath_RepeatedMatches_ReportsEachCauseOnce()
    {
        var causes = FurionResidueDumper.ClassifyPath("Timer TimerHolder TimerQueue Timer");

        var cause = (await Assert.That(causes).HasSingleItem())!;
        await Assert.That(cause.Cause).Contains("Timer");
    }

    /// <summary>
    /// 验证非转储文件不会被当成干净结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AnalyzeDump_NonDumpFile_FailsInsteadOfReportingClean(CancellationToken cancellationToken)
    {
        var path = Path.Combine(TestHelpers.CreateTempDirectory(), "not-a-dump.bin");
        File.WriteAllText(path, "this is not a crash dump");
        try
        {
            var exception = (await Assert.That(() => FurionResidueDumper.AnalyzeDump(path, maxContexts: 1, cancellationToken: cancellationToken)).ThrowsExactly<InvalidOperationException>())!;

            await Assert.That(exception.Message).Contains("dump").WithComparison(StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(Path.GetDirectoryName(path)!);
        }
    }

    /// <summary>
    /// 验证没有存活装载上下文时不判定为零残留
    /// </summary>
    [Test]
    public async Task ClassifyNoLiveContexts_ReportsInconclusive()
    {
        var all = FurionResidueDumper.ClassifyNoLiveContexts("dump.dmp");
        var targeted = FurionResidueDumper.ClassifyNoLiveContexts("dump.dmp", "report", "demo");

        await Assert.That(all.Verdict).IsEqualTo(FurionResidueVerdict.Inconclusive);
        await Assert.That(targeted.Verdict).IsEqualTo(FurionResidueVerdict.Inconclusive);
        await Assert.That(targeted.FailureReason).Contains("demo");
        await Assert.That(all.FailureReason).Contains("plugin id");
    }
}
