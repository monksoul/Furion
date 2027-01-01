// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;
using System.Globalization;
using System.Text.Json;

namespace Furion.Tool;

/// <summary>
/// diagnose 子命令处理器
/// </summary>
/// <remarks>
/// 诊断插件卸载后的残留装载上下文，并汇总管理面的签名、激活与待重启发现。
/// 支持 Windows、Linux 与 macOS，只依赖 .NET 运行时。
/// </remarks>
internal static class DiagnoseCommand
{
    /// <summary>
    /// 单次转储分析的时限
    /// </summary>
    /// <remarks>
    /// 值 5 分钟，超时按无结论报告，退出码 6。
    /// </remarks>
    private static readonly TimeSpan s_analysisTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 执行 diagnose 子命令
    /// </summary>
    /// <param name="args">diagnose 之后的命令行参数</param>
    /// <returns>退出码，取值见 <see cref="CliExitCodes" /></returns>
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length > 0 && args[0] is "-h" or "--help")
        {
            PrintUsage();
            return 0;
        }

        if (!TryParse(args, out var settings, out var error))
        {
            CliOutput.WriteFailure("diagnose",
                new CliFailure(CliErrorCodes.Usage, error ?? "Invalid arguments.",
                    "Run 'furion diagnose --help' for the options."));
            return CliExitCodes.UsageError;
        }

        await settings.Connection.WarnIfTokenFromCommandLineAsync();

        using var managementBudget = CancellationTokenSource.CreateLinkedTokenSource(CliAmbient.CancellationToken);
        managementBudget.CancelAfter(TimeSpan.FromSeconds(8));
        IReadOnlyList<FurionDiagnosticFinding> findings;
        string? managementReport;
        try
        {
            var management = await FurionResidueDumper
                .TryFetchManagementAsync(settings.Connection.HttpBase, settings.Connection.Token, settings.PluginId, managementBudget.Token)
                .ConfigureAwait(false);
            findings = management.Findings;
            managementReport = management.ManagementReport;
        }
        catch (OperationCanceledException) when (!CliAmbient.CancellationToken.IsCancellationRequested)
        {
            if (settings.HttpOnly && settings.ExistingDump is null)
            {
                CliOutput.WriteFailure("diagnose", new CliFailure(
                    FurionDiagnoseCodes.ManagementUnreachable,
                    "The management endpoint did not answer within the diagnosis budget.",
                    "Pass --http with a reachable management mount prefix, for example " + FurionManagementDefaults.ExampleBaseUrl + "."));
                return CliExitCodes.InternalError;
            }

            CliOutput.WriteWarning("diagnose.management_timeout", "the management endpoint did not answer within the diagnosis budget; continuing with the dump-based analysis only.");
            findings = [];
            managementReport = null;
        }

        if (settings.ExistingDump is { Length: > 0 } existingDump)
        {
            return AnalyzeExistingDump(settings, existingDump, findings, managementReport);
        }

        if (settings.HttpOnly)
        {
            return ReportManagementOnly(settings, findings, managementReport);
        }

        var processId = FurionResidueDumper.ResolveProcessId(settings.ProcessName, settings.ProcessId);
        if (processId is null)
        {
            CliOutput.WriteFailure("diagnose", new CliFailure(
                FurionDiagnoseCodes.ProcessNotFound,
                "No attachable .NET process matched the selection.",
                "Pass --pid <pid> from 'dotnet info', or --process-name <name> matching the host process; use --http for management-only diagnosis."));
            return CliExitCodes.InternalError;
        }

        string dumpPath;
        try
        {
            dumpPath = await Task.Run(() => FurionResidueDumper.CollectFullDump(processId.Value, settings.OutputDir),
                    CliAmbient.CancellationToken)
                .WaitAsync(TimeSpan.FromMinutes(10), CliAmbient.CancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            if (CliAmbient.CancellationToken.IsCancellationRequested)
            {
                CliOutput.WriteFailure("diagnose",
                    new CliFailure(CliErrorCodes.Canceled, "The command was canceled.", null));
                return CliExitCodes.Canceled;
            }

            CliOutput.WriteFailure("diagnose", new CliFailure(
                FurionDiagnoseCodes.DumpCollectFailed,
                "Failed to collect the dump: " + exception.Message,
                "On Linux, dump collection may need createdump permissions or elevated privileges; see the runtime diagnostics documentation.",
                Details: BuildFindingsDetails(findings, managementReport)));
            return CliExitCodes.InternalError;
        }

        FurionResidueFinding finding;
        try
        {
            finding = AnalyzeDumpWithBudget(dumpPath, settings, managementReport, out var analysisTimedOut);
            if (analysisTimedOut)
            {
                return WriteAnalysisTimeout(settings, dumpPath, processId.Value, findings, managementReport);
            }
        }
        catch (Exception exception)
        {
            if (CliAmbient.CancellationToken.IsCancellationRequested)
            {
                CliOutput.WriteFailure("diagnose",
                    new CliFailure(CliErrorCodes.Canceled, "The command was canceled.", null));
                return CliExitCodes.Canceled;
            }

            CliOutput.WriteFailure("diagnose", new CliFailure(
                FurionDiagnoseCodes.DumpAnalyzeFailed,
                "Failed to analyze the dump: " + exception.Message,
                "The dump may be incomplete; rerun after the host has settled, or inspect the dump with a native debugger.",
                Details: BuildFindingsDetails(findings, managementReport)));
            return CliExitCodes.InternalError;
        }

        if (finding.Verdict == FurionResidueVerdict.Failed)
        {
            return WriteFailedVerdict(finding, dumpPath, findings, managementReport);
        }

        if (finding.Verdict == FurionResidueVerdict.Inconclusive)
        {
            findings =
            [
                .. findings, new FurionDiagnosticFinding(
                    FurionDiagnoseCodes.Inconclusive,
                    FurionDiagnosticSeverity.Info,
                    "load-contexts",
                    finding.FailureReason ?? "Live load contexts were found but could not be attributed.",
                    "Rerun with --plugin-id <id> right after unloading that plugin to get a residue verdict.")
            ];
        }

        finding = AttachAggregatedFindings(finding, findings);

        var dumpRetained = ShouldRetainDump(finding, settings.KeepDump);
        EmitReport(settings, processId.Value, finding, dumpRetained);
        var exitCode = ResolveExitCode(finding);
        ReleaseCollectedDump(settings, dumpPath, !ShouldRetainDump(finding, keepDump: false));
        return exitCode;
    }

    /// <summary>
    /// 分析已保存的转储文件，不采集活进程
    /// </summary>
    /// <remarks>
    /// 不删除传入的转储文件。
    /// </remarks>
    /// <param name="settings">命令行设置</param>
    /// <param name="existingDump">已保存的转储文件路径</param>
    /// <param name="findings">已聚合的管理面发现</param>
    /// <param name="managementReport">管理面残留报告原文，没有时为空</param>
    /// <returns>诊断退出码</returns>
    private static int AnalyzeExistingDump(DiagnoseSettings settings, string existingDump,
        IReadOnlyList<FurionDiagnosticFinding> findings, string? managementReport)
    {
        if (!File.Exists(existingDump))
        {
            CliOutput.WriteFailure("diagnose", new CliFailure(
                FurionDiagnoseCodes.DumpNotFound,
                $"The dump file '{existingDump}' does not exist.",
                "Check the path, or collect a dump first with 'furion diagnose' against a live host."));
            return CliExitCodes.IOError;
        }

        FurionResidueFinding finding;
        try
        {
            finding = AnalyzeDumpWithBudget(existingDump, settings, managementReport, out var analysisTimedOut);
            if (analysisTimedOut)
            {
                return WriteAnalysisTimeout(settings, existingDump, processId: 0, findings, managementReport);
            }
        }
        catch (Exception exception)
        {
            if (CliAmbient.CancellationToken.IsCancellationRequested)
            {
                CliOutput.WriteFailure("diagnose",
                    new CliFailure(CliErrorCodes.Canceled, "The command was canceled.", null));
                return CliExitCodes.Canceled;
            }

            CliOutput.WriteFailure("diagnose", new CliFailure(
                FurionDiagnoseCodes.DumpAnalyzeFailed,
                "Failed to analyze the dump: " + exception.Message,
                "Verify the dump is complete and matches the current platform; inspect it with a native debugger otherwise."));
            return CliExitCodes.InternalError;
        }

        if (finding.Verdict == FurionResidueVerdict.Failed)
        {
            return WriteFailedVerdict(finding, findings: findings, managementReport: managementReport);
        }

        if (finding.Verdict == FurionResidueVerdict.Inconclusive)
        {
            findings =
            [
                .. findings, new FurionDiagnosticFinding(
                    FurionDiagnoseCodes.Inconclusive,
                    FurionDiagnosticSeverity.Info,
                    "load-contexts",
                    finding.FailureReason ?? "Live load contexts were found but could not be attributed.",
                    "Rerun with --plugin-id <id> right after unloading that plugin to get a residue verdict.")
            ];
        }

        finding = AttachAggregatedFindings(finding, findings);

        EmitReport(settings, processId: 0, finding);
        return ResolveExitCode(finding);
    }

    /// <summary>
    /// 只输出管理面聚合结论，不采集转储
    /// </summary>
    /// <param name="settings">命令行设置</param>
    /// <param name="findings">已聚合的管理面发现</param>
    /// <param name="managementReport">管理面残留报告原文，没有时为空</param>
    /// <returns>诊断退出码</returns>
    private static int ReportManagementOnly(DiagnoseSettings settings, IReadOnlyList<FurionDiagnosticFinding> findings,
        string? managementReport)
    {
        var finding = new FurionResidueFinding(
            FurionResidueVerdict.Skipped,
            dumpPath: null,
            liveContextCount: 0,
            chains: [],
            causes: [],
            managementReport,
            findings);

        EmitReport(settings, processId: 0, finding);
        return ResolveExitCode(finding);
    }

    /// <summary>
    /// 合并管理面发现与转储裁决
    /// </summary>
    /// <remarks>
    /// 裁决为干净且有警告或错误级发现时，结果为 <see cref="FurionResidueVerdict.Inconclusive" />。
    /// </remarks>
    /// <param name="finding">原始转储诊断结果</param>
    /// <param name="findings">已聚合的管理面发现</param>
    /// <returns>附带发现且裁决一致的结果</returns>
    internal static FurionResidueFinding AttachAggregatedFindings(FurionResidueFinding finding,
        IReadOnlyList<FurionDiagnosticFinding> findings)
    {
        var verdict = finding.Verdict;
        var failureReason = finding.FailureReason;
        if (verdict == FurionResidueVerdict.Clean
            && findings.Any(static item => item.Severity >= FurionDiagnosticSeverity.Warning))
        {
            verdict = FurionResidueVerdict.Inconclusive;
            failureReason = "Management findings contain warning or error evidence; a zero-residue verdict cannot be claimed. Resolve or inspect those findings, then rerun diagnosis.";
        }

        return new FurionResidueFinding(
            verdict,
            finding.DumpPath,
            finding.LiveContextCount,
            finding.Chains,
            finding.Causes,
            finding.ManagementReport,
            findings,
            failureReason);
    }

    /// <summary>
    /// 输出无法给出结论的原因
    /// </summary>
    /// <param name="finding">诊断结果</param>
    /// <param name="dumpPath">本次采集的转储文件路径，默认空</param>
    /// <param name="findings">已聚合的管理面发现，默认空</param>
    /// <param name="managementReport">管理面残留报告原文，默认空时使用诊断结果里的原文</param>
    /// <returns>工具错误退出码</returns>
    private static int WriteFailedVerdict(FurionResidueFinding finding, string? dumpPath = null,
        IReadOnlyList<FurionDiagnosticFinding>? findings = null, string? managementReport = null)
    {
        if (dumpPath is not null)
        {
            WriteDumpRetained(dumpPath);
        }

        var reason = finding.FailureReason ?? "The dump does not contain enough evidence to conclude.";
        var noRuntime = reason.Contains("no managed runtime", StringComparison.OrdinalIgnoreCase);
        CliOutput.WriteFailure("diagnose", new CliFailure(
            noRuntime ? FurionDiagnoseCodes.NoRuntime : FurionDiagnoseCodes.Inconclusive,
            reason,
            noRuntime
                ? "Rerun diagnosis against a live .NET host, or verify the dump file contains a full managed heap."
                : "Keep the dump for inspection, rerun after the host has settled, or inspect the GC root chains with a native debugger.",
            Details: BuildFindingsDetails(findings ?? [], managementReport ?? finding.ManagementReport)));
        return CliExitCodes.InternalError;
    }

    /// <summary>
    /// 判断本次采集的转储是否必须保留
    /// </summary>
    /// <remarks>
    /// 需要显式保留、结论不是干净或跳过，或存在警告及以上发现时返回真。
    /// </remarks>
    /// <param name="finding">诊断结果</param>
    /// <param name="keepDump">调用方是否显式要求保留转储</param>
    /// <returns>必须保留转储时返回真</returns>
    internal static bool ShouldRetainDump(FurionResidueFinding finding, bool keepDump) =>
        keepDump
        || finding.Verdict is not (FurionResidueVerdict.Clean or FurionResidueVerdict.Skipped)
        || finding.Findings.Any(static item => item.Severity >= FurionDiagnosticSeverity.Warning);

    /// <summary>
    /// 在分析预算内分析转储
    /// </summary>
    /// <param name="dumpPath">转储文件路径</param>
    /// <param name="settings">命令行设置</param>
    /// <param name="managementReport">管理面残留报告原文，没有时为空</param>
    /// <param name="timedOut">分析是否因预算耗尽被停止</param>
    /// <returns>分析结果，超时时为空</returns>
    private static FurionResidueFinding AnalyzeDumpWithBudget(string dumpPath, DiagnoseSettings settings,
        string? managementReport, out bool timedOut)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(CliAmbient.CancellationToken);
        budget.CancelAfter(s_analysisTimeout);
        try
        {
            timedOut = false;
            return FurionResidueDumper.AnalyzeDump(dumpPath, settings.MaxContexts, managementReport, settings.PluginId,
                budget.Token);
        }
        catch (OperationCanceledException) when (!CliAmbient.CancellationToken.IsCancellationRequested)
        {
            timedOut = true;
            return null!;
        }
    }

    /// <summary>
    /// 输出分析超时的无结论报告
    /// </summary>
    /// <param name="settings">命令行设置</param>
    /// <param name="dumpPath">转储文件路径</param>
    /// <param name="processId">进程号，已保存转储传 0</param>
    /// <param name="findings">已聚合的管理面发现</param>
    /// <param name="managementReport">管理面残留报告原文，没有时为空</param>
    /// <returns>诊断退出码</returns>
    private static int WriteAnalysisTimeout(DiagnoseSettings settings, string dumpPath, int processId,
        IReadOnlyList<FurionDiagnosticFinding> findings, string? managementReport)
    {
        var timeoutFinding = new FurionDiagnosticFinding(
            FurionDiagnoseCodes.Inconclusive,
            FurionDiagnosticSeverity.Warning,
            "analysis",
            $"Dump analysis exceeded the {s_analysisTimeout.TotalMinutes:0} minute budget and was stopped.",
            "Inspect the dump with a native debugger, or rerun with a smaller --max-contexts budget.");
        var finding = new FurionResidueFinding(
            FurionResidueVerdict.Inconclusive,
            dumpPath,
            liveContextCount: 0,
            chains: [],
            causes: [],
            managementReport,
            [.. findings, timeoutFinding],
            failureReason: $"Dump analysis exceeded the {s_analysisTimeout.TotalMinutes:0} minute budget and was stopped.");
        EmitReport(settings, processId, finding, dumpRetained: true);
        WriteDumpRetained(dumpPath);
        return ResolveExitCode(finding);
    }

    /// <summary>
    /// 提示保留下来的转储路径
    /// </summary>
    /// <remarks>
    /// JSON 模式下提示写标准错误，标准输出只留结构化结果。
    /// </remarks>
    /// <param name="dumpPath">转储文件路径</param>
    private static void WriteDumpRetained(string dumpPath)
    {
        var writer = CliAmbient.Globals.Json ? Console.Error : Console.Out;
        writer.WriteLine("dump retained: " + dumpPath);
        writer.WriteLine("warning: " + FurionDiagnoseDumpHint.CredentialWarning);
        writer.WriteLine("cleanup: " + FurionDiagnoseDumpHint.BuildCleanupCommand(dumpPath));
    }

    /// <summary>
    /// 按保留设置处理本次采集的转储文件
    /// </summary>
    /// <remarks>
    /// 只在结论干净且未要求保留时删除转储，并删除已空的输出目录。
    /// 发现残留、分析失败与超时都保留文件。
    /// </remarks>
    /// <param name="settings">命令行设置</param>
    /// <param name="dumpPath">本次采集的转储文件路径</param>
    /// <param name="deletable">结果是否允许删除转储</param>
    private static void ReleaseCollectedDump(DiagnoseSettings settings, string dumpPath, bool deletable)
    {
        if (settings.KeepDump || !deletable)
        {
            WriteDumpRetained(dumpPath);
            return;
        }

        try
        {
            File.Delete(dumpPath);
            var directory = Path.GetDirectoryName(dumpPath);
            if (!settings.OutputDirectoryExplicit
                && directory is { Length: > 0 }
                && Directory.Exists(directory)
                && Directory.GetFileSystemEntries(directory).Length == 0)
            {
                Directory.Delete(directory);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            CliOutput.WriteWarning("diagnose.dump_delete_failed", "the collected dump could not be deleted (" + exception.Message +
                                    "); delete it manually: " + dumpPath);
        }
    }

    /// <summary>
    /// 构造失败信封里已采集的管理面结果
    /// </summary>
    /// <param name="findings">已采集的管理面发现</param>
    /// <param name="managementReport">已采集的管理面报告</param>
    /// <returns>没有内容时为空</returns>
    internal static JsonElement? BuildFindingsDetails(IReadOnlyList<FurionDiagnosticFinding> findings, string? managementReport)
    {
        if (findings.Count == 0 && string.IsNullOrEmpty(managementReport))
        {
            return null;
        }

        return JsonSerializer.SerializeToElement(new
        {
            findings = findings.Select(static item => new
            {
                code = item.Code,
                severity = item.Severity.ToString(),
                target = item.Target,
                message = item.Message,
                remediation = item.Remediation
            }),
            managementReport
        }, CliOutput.JsonOptions);
    }

    /// <summary>
    /// 判断诊断 JSON 信封是否应报告成功
    /// </summary>
    /// <param name="finding">诊断结果</param>
    /// <returns>退出码为成功时返回真</returns>
    internal static bool ResolveJsonOk(FurionResidueFinding finding) => ResolveExitCode(finding) == CliExitCodes.Success;

    /// <summary>
    /// 按诊断结果给出退出码
    /// </summary>
    /// <remarks>
    /// 没有告警级发现且结论为干净或跳过时返回成功。
    /// 没有告警级发现却无法下结论时返回工具失败。
    /// 告警只来自管理面不可达、未授权或端点缺失时返回工具失败，其余返回诊断发现问题。
    /// </remarks>
    /// <param name="finding">诊断结果</param>
    /// <returns>进程退出码</returns>
    private static int ResolveExitCode(FurionResidueFinding finding)
    {
        var hasWarning = finding.Findings.Any(static item => item.Severity >= FurionDiagnosticSeverity.Warning);
        switch (hasWarning)
        {
            case false when finding.Verdict is FurionResidueVerdict.Clean or FurionResidueVerdict.Skipped:
                return CliExitCodes.Success;
            case false when finding.Verdict is FurionResidueVerdict.Inconclusive:
                return CliExitCodes.InternalError;
        }

        var gaps = finding.Findings
            .Where(static item =>
                item.Code is FurionDiagnoseCodes.ManagementUnreachable
                    or FurionDiagnoseCodes.ManagementUnauthorized
                    or FurionDiagnoseCodes.ManagementEndpointMissing)
            .ToArray();
        var gapOnly = gaps.Length > 0
                      && finding.Findings.All(item =>
                          item.Severity < FurionDiagnosticSeverity.Warning || gaps.Contains(item));
        return gapOnly ? CliExitCodes.InternalError : CliExitCodes.DiagnosticsFound;
    }

    /// <summary>
    /// 输出英文诊断报告
    /// </summary>
    /// <param name="settings">命令行设置</param>
    /// <param name="processId">目标进程号，没有时传 0</param>
    /// <param name="finding">诊断结果</param>
    /// <param name="dumpRetained">本次是否保留转储，默认假</param>
    private static void EmitReport(DiagnoseSettings settings, int processId, FurionResidueFinding finding, bool dumpRetained = false)
    {
        if (CliAmbient.Globals.Json)
        {
            var payload = new
            {
                ok = ResolveJsonOk(finding),
                command = "diagnose",
                data = new
                {
                    verdict = finding.Verdict.ToString(),
                    processId,
                    pluginId = settings.PluginId,
                    dumpPath = finding.DumpPath,
                    dumpRetentionHint = dumpRetained && finding.DumpPath is { Length: > 0 } retainedPath
                        ? FurionDiagnoseDumpHint.BuildCleanupCommand(retainedPath)
                        : null,
                    liveContextCount = finding.LiveContextCount,
                    chains =
                        finding.Chains.Select(static chain =>
                            new { rootDescription = chain.RootDescription, path = chain.Path }),
                    causes =
                        finding.Causes.Select(static cause => new { cause = cause.Cause, fix = cause.Fix }),
                    findings = finding.Findings.Select(static item => new
                    {
                        code = item.Code,
                        severity = item.Severity.ToString(),
                        target = item.Target,
                        message = item.Message,
                        remediation = item.Remediation
                    }),
                    managementReport = finding.ManagementReport
                }
            };
            Console.WriteLine(JsonSerializer.Serialize(payload, CliOutput.JsonOptions));
            return;
        }

        Console.WriteLine();
        Console.WriteLine("================ Furion diagnosis ================");
        Console.WriteLine($"Process : {(processId is 0 ? "n/a" : processId.ToString())}");
        Console.WriteLine($"Plugin  : {settings.PluginId ?? "unspecified"}");
        Console.WriteLine($"Dump    : {finding.DumpPath ?? "not collected"}");
        if (finding.DumpPath is not null && File.Exists(finding.DumpPath))
        {
            var size = new FileInfo(finding.DumpPath).Length;
            Console.WriteLine(
                $"Size    : {size / 1024.0 / 1024.0:0.0} MB (a full dump can be as large as the host's memory; delete it after use).");
        }

        Console.WriteLine();

        if (finding.Findings.Count > 0)
        {
            Console.WriteLine("-- Management findings --------------------------------------------");
            foreach (var item in finding.Findings)
            {
                Console.WriteLine($"[{item.Severity}] {item.Code} ({item.Target})");
                Console.WriteLine($"    what happened: {item.Message}");
                Console.WriteLine($"    how to fix   : {item.Remediation}");
            }

            Console.WriteLine();
        }

        if (!string.IsNullOrWhiteSpace(finding.ManagementReport))
        {
            Console.WriteLine("-- Management residue report -------------------------------------");
            Console.WriteLine(finding.ManagementReport);
            Console.WriteLine();
        }

        if (finding.Verdict == FurionResidueVerdict.Clean && ResolveExitCode(finding) == CliExitCodes.Success)
        {
            Console.WriteLine(settings.PluginId is null
                ? "[OK] No live plugin load context was found. The unload is clean (zero residue)."
                : $"[OK] No live load context remains for plugin '{settings.PluginId}'. The unload is clean (zero residue).");
            Console.WriteLine("====================================================");
            return;
        }

        if (finding.Verdict == FurionResidueVerdict.Clean)
        {
            Console.WriteLine("[i]  Diagnosis is inconclusive; warning or error findings prevent a zero-residue verdict.");
            Console.WriteLine("      Resolve or inspect those findings, then rerun diagnosis.");
            Console.WriteLine("====================================================");
            return;
        }

        if (finding.Verdict == FurionResidueVerdict.Skipped)
        {
            Console.WriteLine("[i]  Dump collection was skipped; only management API findings are shown above.");
            Console.WriteLine("      Run without --http-only to collect a dump and verify live load contexts.");
            Console.WriteLine("====================================================");
            return;
        }

        if (finding.Verdict == FurionResidueVerdict.Inconclusive)
        {
            Console.WriteLine("[i]  Diagnosis is inconclusive; no clean verdict is claimed.");
            Console.WriteLine("      " + (finding.FailureReason ?? "The dump does not contain enough evidence to conclude."));
            if (settings.PluginId is null && finding.LiveContextCount > 0)
            {
                Console.WriteLine("      Rerun with --plugin-id <id> right after unloading that plugin to get a verdict.");
            }

            Console.WriteLine("====================================================");
            return;
        }

        Console.WriteLine(settings.PluginId is null
            ? $"[!]  {finding.LiveContextCount} live plugin load context(s) remain after unload."
            : $"[!]  {finding.LiveContextCount} live load context(s) remain for plugin '{settings.PluginId}' after unload.");
        Console.WriteLine();
        foreach (var chain in finding.Chains)
        {
            Console.WriteLine($"GC root: {chain.RootDescription}");
            foreach (var frame in chain.Path)
            {
                Console.WriteLine("    -> " + frame);
            }

            Console.WriteLine();
        }

        Console.WriteLine("--------------------------- Summary -----------------------------");
        if (finding.Causes.Count > 0)
        {
            Console.WriteLine("Likely causes and fixes:");
            foreach (var cause in finding.Causes)
            {
                Console.WriteLine("  - Cause: " + cause.Cause);
                Console.WriteLine("    Fix  : " + cause.Fix);
            }
        }
        else
        {
            Console.WriteLine("No recognizable root pattern was matched. Inspect the GC root chains above.");
            Console.WriteLine(
                "Common causes: static events or fields, timers, background threads, uncancelled delegates, or captured closures.");
        }

        Console.WriteLine();
        Console.WriteLine(
            "If a host- or provider-owned cache holds plugin types, implement IFurionCacheAnchor in the host/provider root container.");
        Console.WriteLine(
            "Plugin code should clear its own caches in StopAsync/DisposeAsync; if a third-party cache has no cleanup API, use a process plugin.");
        Console.WriteLine("The full dump is kept for deeper inspection.");
        Console.WriteLine("==================================================================");
    }

    /// <summary>
    /// 解析 diagnose 子命令参数
    /// </summary>
    /// <param name="args">diagnose 之后的命令行参数</param>
    /// <param name="settings">解析结果</param>
    /// <param name="error">错误提示，成功时为空</param>
    /// <returns>解析成功返回真，失败返回假</returns>
    private static bool TryParse(string[] args, out DiagnoseSettings settings, out string? error)
    {
        settings = new DiagnoseSettings
        {
            OutputDir = Path.Combine(Path.GetTempPath(),
                "furion-residue-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)),
            MaxContexts = 5
        };

        for (var index = 0; index < args.Length; index++)
        {
            if (CliConnectionOptions.TryParseOption(args, ref index, settings.Connection, allowTimeout: false, out var connectionError))
            {
                if (connectionError is not null)
                {
                    error = connectionError;
                    return false;
                }

                continue;
            }

            switch (args[index])
            {
                case "-p" or "--pid":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var pidText) || !int.TryParse(pidText, out var pid))
                    {
                        error = "Missing or invalid value for --pid.";
                        return false;
                    }

                    settings.ProcessId = pid;
                    break;
                case "-n" or "--process-name":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var name))
                    {
                        error = "Missing value for --process-name.";
                        return false;
                    }

                    settings.ProcessName = name;
                    break;
                case "--plugin-id":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var pluginId))
                    {
                        error = "Missing value for --plugin-id.";
                        return false;
                    }

                    settings.PluginId = pluginId;
                    break;
                case "--dump":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var dump))
                    {
                        error = "Missing value for --dump.";
                        return false;
                    }

                    settings.ExistingDump = dump;
                    break;
                case "--http-only":
                    settings.HttpOnly = true;
                    break;
                case "-o" or "--output":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var output))
                    {
                        error = "Missing value for --output.";
                        return false;
                    }

                    settings.OutputDir = output;
                    settings.OutputDirectoryExplicit = true;
                    break;
                case "--keep-dump":
                    settings.KeepDump = true;
                    break;
                case "--max-contexts":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var maxText) || !int.TryParse(maxText, out var max) || max <= 0)
                    {
                        error = "Missing or invalid value for --max-contexts; use a positive integer.";
                        return false;
                    }

                    settings.MaxContexts = max;
                    break;
                default:
                    error = $"Unknown argument: {args[index]}";
                    return false;
            }
        }

        var targetCount = (settings.ProcessId is null ? 0 : 1)
            + (string.IsNullOrWhiteSpace(settings.ProcessName) ? 0 : 1)
            + (settings.ExistingDump is null ? 0 : 1);
        if (targetCount > 1)
        {
            error = "Pass only one of --pid, --process-name or --dump.";
            return false;
        }

        if (settings.ProcessId is null && string.IsNullOrWhiteSpace(settings.ProcessName)
                                       && settings.ExistingDump is null && !settings.HttpOnly)
        {
            error =
                "Pass --pid <pid> or --process-name <name> for a live host, --dump <file> for a saved dump, or --http-only for management findings.";
            return false;
        }

        if (settings is { HttpOnly: true, Connection.HttpBase: null })
        {
            error = "--http-only needs --http <base-url> to read the management API.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// 打印 diagnose 子命令用法
    /// </summary>
    private static void PrintUsage()
    {
        Console.WriteLine("Usage: furion diagnose [target] [options]");
        Console.WriteLine();
        Console.WriteLine("Target (one of):");
        Console.WriteLine("  -p, --pid <pid>            Target .NET process id, then collect and analyze a dump.");
        Console.WriteLine("  -n, --process-name <name>  Target process name, without .exe on Windows.");
        Console.WriteLine("      --dump <file.dmp>      Analyze an already saved dump, no live process needed.");
        Console.WriteLine("      --http-only            Only aggregate the management API findings (needs --http).");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine(
            "      --plugin-id <id>       Attribute live load contexts to this plugin id; a residue verdict requires it.");
        Console.WriteLine(
            "      --http <base-url>      Read the host management API first; include the management mount prefix, e.g. " + FurionManagementDefaults.ExampleBaseUrl + ".");
        Console.WriteLine(
            "      --token <token>        Bearer token for management endpoints; falls back to the FURION_TOKEN environment variable.");
        Console.WriteLine("  -o, --output <dir>         Directory for the dump, default is the system temp directory.");
        Console.WriteLine("      --max-contexts <n>     Max load contexts to root-chain, default is 5.");
        Console.WriteLine(
            "      --keep-dump            Keep the collected dump; without it the dump is deleted after a clean run.");
        Console.WriteLine("  -h, --help                 Show this help.");
        Console.WriteLine();
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// diagnose 子命令设置
    /// </summary>
    private sealed class DiagnoseSettings
    {
        /// <summary>
        /// 目标进程号，默认空
        /// </summary>
        public int? ProcessId { get; set; }

        /// <summary>
        /// 目标进程名，默认空
        /// </summary>
        public string? ProcessName { get; set; }

        /// <summary>
        /// 目标插件标识，默认空
        /// </summary>
        /// <remarks>
        /// 传入时只归因这个插件，不传时统计全部存活装载上下文。
        /// </remarks>
        public string? PluginId { get; set; }

        /// <summary>
        /// 管理面连接选项
        /// </summary>
        /// <remarks>
        /// 令牌默认取 <c>FURION_TOKEN</c>。
        /// </remarks>
        public CliConnectionOptions Connection { get; } = CliConnectionOptions.Create();

        /// <summary>
        /// 转储输出目录
        /// </summary>
        /// <remarks>
        /// 未传 <c>--output</c> 时用系统临时目录下的时间戳子目录。
        /// </remarks>
        public string OutputDir { get; set; } = string.Empty;

        /// <summary>
        /// 输出目录是否由调用方显式指定，默认假
        /// </summary>
        public bool OutputDirectoryExplicit { get; set; }

        /// <summary>
        /// 最多定位引用链的装载上下文数量，默认 5
        /// </summary>
        public int MaxContexts { get; set; }

        /// <summary>
        /// 是否保留本次采集的转储，默认假
        /// </summary>
        public bool KeepDump { get; set; }

        /// <summary>
        /// 已保存的转储文件路径，默认空
        /// </summary>
        /// <remarks>
        /// 传入时只分析这个文件，不采集活进程。
        /// </remarks>
        public string? ExistingDump { get; set; }

        /// <summary>
        /// 是否只聚合管理面结论，默认假
        /// </summary>
        /// <remarks>
        /// 为真时跳过转储采集，必须传 <c>--http</c>。
        /// </remarks>
        public bool HttpOnly { get; set; }
    }
}
