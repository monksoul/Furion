// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 诊断管理面报告与裁决测试
/// </summary>
/// <remarks>
/// 残留报告使用数组形状。
/// 干净裁决需要管理面明确的 <c>clean</c> 证据。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证数组残留报告的探针与持有源解析
    /// </summary>
    [Test]
    public async Task Diagnose_ArrayResidueReport_SurfacesProbesAndLeakDetails()
    {
        const string residue = """
            [
              {"pluginId":"clean-demo","status":"clean","staleBackup":false,"leaks":[],"probes":[{"source":"json","status":"clean"}]},
              {"pluginId":"demo","status":"restart-pending","staleBackup":true,
               "leaks":[{"source":"static-caches","retainedCount":2,"recommendation":"Clear static cache entries before unload.","detail":"System.Demo.Cache (2)"}],
               "probes":[{"source":"host-caches","status":"failed"},{"source":"json","status":"unknown"},{"source":"array-pools","status":"clean"}]},
              {"pluginId":"leaky","status":"leak-suspected","staleBackup":false,
               "leaks":[{"source":"non-collectible-loads","retainedCount":1,"recommendation":"Use the plugin load context.","detail":"assembly-load-file: Demo was loaded from C:/demo/Demo.dll"}]}
            ]
            """;
        using var server = new DiagnoseManagementServer(path => path switch
        {
            "/plugins/residue" => (200, residue),
            "/plugins/pending-restarts" => (200, "[]"),
            "/plugins" => (200, "{\"items\":[]}"),
            _ => (404, string.Empty)
        });

        var findings = await FurionResidueDumper.TryFetchManagementFindingsAsync(server.BaseUrl, null, null);

        await Assert.That(findings.Any(static finding => finding.Target == "clean-demo")).IsFalse();
        var restart = (await Assert.That(findings).HasSingleItem(static finding =>
            finding.Code == FurionDiagnoseCodes.ResidueRestartPending && finding.Target == "demo"))!;
        await Assert.That(restart.Message).Contains("static-caches");
        await Assert.That(restart.Message).Contains("2 retained");
        await Assert.That(restart.Message).Contains("System.Demo.Cache (2)");
        await Assert.That(restart.Remediation).Contains("Clear static cache entries before unload.");
        var stale = (await Assert.That(findings).HasSingleItem(static finding =>
            finding.Code == FurionDiagnoseCodes.PendingRestart && finding.Target == "demo"))!;
        await Assert.That(stale.Message).Contains("stale upgrade backup");
        await Assert.That(stale.Severity).IsEqualTo(FurionDiagnosticSeverity.Warning);
        var failed = (await Assert.That(findings).HasSingleItem(static finding =>
            finding.Code == FurionDiagnoseCodes.Inconclusive && finding.Target == "demo"))!;
        await Assert.That(failed.Severity).IsEqualTo(FurionDiagnosticSeverity.Warning);
        await Assert.That(failed.Message).Contains("host-caches");
        await Assert.That(failed.Message).Contains("json");
        await Assert.That(failed.Message).Contains("unknown, not clean");
        var leaky = (await Assert.That(findings).HasSingleItem(static finding =>
            finding.Code == FurionDiagnoseCodes.ResidueLeakSuspected && finding.Target == "leaky"))!;
        await Assert.That(leaky.Message).Contains("non-collectible-loads");
        await Assert.That(leaky.Message).Contains("assembly-load-file: Demo was loaded from C:/demo/Demo.dll");
        await Assert.That(leaky.Remediation).Contains("Use the plugin load context.");
    }

    /// <summary>
    /// 验证干净证据的字段完整性
    /// </summary>
    [Test]
    public async Task HasManagementCleanEvidence_RejectsMalformedOrContradictoryRows()
    {
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(
                """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[{"source":"x"}],"probes":[]}]""", "demo"))
            .IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(
                """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[]}]""", "demo"))
            .IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(
                """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[],"probes":null}]""", "demo"))
            .IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(
                """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[],"probes":[{"status":"clean"}]}]""", "demo"))
            .IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(
                """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[],"probes":[]},{"pluginId":"demo","status":"leak-suspected","staleBackup":false,"leaks":[],"probes":[]}]""", "demo"))
            .IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(
                """[{"pluginId":"demo","status":"clean","leaks":[],"probes":[]}]""", "demo"))
            .IsFalse();
    }

    /// <summary>
    /// 验证未知残留状态与单次读取
    /// </summary>
    [Test]
    public async Task Diagnose_HttpOnlyUnknownResidue_WarnsOnceAndExitsDiagnosticsFound()
    {
        const string residue = """[{"pluginId":"demo","status":"unknown","staleBackup":false,"leaks":[],"probes":[]}]""";
        var residueCalls = 0;
        using var server = new DiagnoseManagementServer(path =>
        {
            if (path == "/plugins/residue")
            {
                Interlocked.Increment(ref residueCalls);
                return (200, residue);
            }

            return path switch
            {
                "/plugins/pending-restarts" => (200, "[]"),
                "/plugins" => (200, "{\"items\":[]}"),
                _ => (404, string.Empty)
            };
        });

        var (exitCode, output) = await RunProgramCapturingOutputAsync(
            ["diagnose", "--http-only", "--http", server.BaseUrl]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.DiagnosticsFound);
        await Assert.That(residueCalls).IsEqualTo(1)
            .Because("findings and clean evidence must come from the same residue response.");
        await Assert.That(output).Contains("not confirmed clean");
    }

    /// <summary>
    /// 验证列表中插件详情 404 的证据缺口
    /// </summary>
    [Test]
    public async Task Diagnose_ListedPluginDetail404_ReportsManagementGap()
    {
        using var server = new DiagnoseManagementServer(path => path switch
        {
            "/plugins/residue" => (200, "[]"),
            "/plugins/pending-restarts" => (200, "[]"),
            "/plugins" => (200, "{\"items\":[{\"pluginId\":\"demo\",\"state\":\"enabled\"}]}"),
            "/plugins/demo" => (404, string.Empty),
            _ => (404, string.Empty)
        });

        var findings = await FurionResidueDumper.TryFetchManagementFindingsAsync(server.BaseUrl, null, "demo");

        await Assert.That(findings.Any(static finding =>
            finding.Code == FurionDiagnoseCodes.ManagementEndpointMissing && finding.Target == "/plugins/demo")).IsTrue();
    }

    /// <summary>
    /// 验证未启用插件的修复建议使用位置参数
    /// </summary>
    [Test]
    public async Task Diagnose_PluginNotEnabled_RemediationUsesPositionalId()
    {
        using var server = new DiagnoseManagementServer(path => path switch
        {
            "/plugins/residue" => (200, "[]"),
            "/plugins/pending-restarts" => (200, "[]"),
            "/plugins" => (200, "{\"items\":[{\"pluginId\":\"demo\",\"state\":\"installed\"}]}"),
            "/plugins/demo" => (200, "{}"),
            _ => (404, string.Empty)
        });

        var findings = await FurionResidueDumper.TryFetchManagementFindingsAsync(server.BaseUrl, null, "demo");

        var finding = (await Assert.That(findings).HasSingleItem(static item =>
            item.Code == FurionDiagnoseCodes.PluginNotEnabled))!;
        await Assert.That(finding.Remediation).Contains("furion enable demo");
        await Assert.That(finding.Remediation).DoesNotContain("--id");
    }

    /// <summary>
    /// 验证分析超时的 JSON 报告带上转储保留提示
    /// </summary>
    [Test]
    public async Task Diagnose_AnalysisTimeoutJson_IncludesDumpRetentionHint()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var dump = Path.Combine(Path.GetTempPath(), "furion-timeout-hint-" + Guid.NewGuid().ToString("N") + ".dmp");
        await File.WriteAllBytesAsync(dump, [0x01]);
        var settings = CreateDiagnoseSettings(Path.GetTempPath(), explicitOutput: false);
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            InvokePrivate("WriteAnalysisTimeout", settings, dump, 0, Array.Empty<FurionDiagnosticFinding>(), null);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }

        try
        {
            using var document = JsonDocument.Parse(output.ToString().Trim());
            var data = document.RootElement.GetProperty("data");
            await Assert.That(data.GetProperty("dumpRetentionHint").GetString()).Contains(dump);
            await Assert.That(error.ToString()).Contains("may contain credentials");
        }
        finally
        {
            File.Delete(dump);
        }
    }

    /// <summary>
    /// 验证警告级发现阻止干净裁决
    /// </summary>
    [Test]
    public async Task AttachAggregatedFindings_WarningPreventsCleanVerdict()
    {
        var finding = new FurionResidueFinding(FurionResidueVerdict.Clean, "dump.dmp", 0);
        FurionDiagnosticFinding[] warnings =
        [
            new(FurionDiagnoseCodes.PendingRestart, FurionDiagnosticSeverity.Warning, "demo",
                "pending restart", "restart the host")
        ];

        var combined = DiagnoseCommand.AttachAggregatedFindings(finding, warnings);

        await Assert.That(combined.Verdict).IsEqualTo(FurionResidueVerdict.Inconclusive);
        await Assert.That(combined.Findings).Count().IsEqualTo(1);
        await Assert.That(combined.FailureReason).Contains("warning or error evidence");
        await Assert.That(DiagnoseCommand.ResolveJsonOk(combined)).IsFalse();
    }

    /// <summary>
    /// 验证干净证据与失败输出
    /// </summary>
    [Test]
    public async Task Diagnose_CleanRequiresExplicitManagementCleanEvidence()
    {
        const string clean = """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[],"probes":[]}]""";
        const string cleanWithProbe = """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[],"probes":[{"source":"json","status":"clean"}]}]""";
        const string stale = """[{"pluginId":"demo","status":"clean","staleBackup":true,"leaks":[],"probes":[]}]""";
        const string failedProbe = """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[],"probes":[{"source":"json","status":"failed"}]}]""";
        const string pending = """[{"pluginId":"demo","status":"restart-pending","staleBackup":false,"leaks":[],"probes":[]}]""";

        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(clean, "demo")).IsTrue();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(cleanWithProbe, "demo")).IsTrue();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(stale, "demo")).IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(failedProbe, "demo")).IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(pending, "demo")).IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence("not json", "demo")).IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence(clean, null)).IsFalse();
        await Assert.That(FurionResidueDumper.HasManagementCleanEvidence("""{"leaks":[],"unknown":[],"staleBackup":[]}""", "demo")).IsFalse();

        var verdict = FurionResidueDumper.ClassifyNoLiveContexts("dump.dmp", clean, "demo");
        await Assert.That(verdict.Verdict).IsEqualTo(FurionResidueVerdict.Clean);
        await Assert.That(DiagnoseCommand.ResolveJsonOk(verdict)).IsTrue();
        var untargeted = FurionResidueDumper.ClassifyNoLiveContexts("dump.dmp", clean, null);
        await Assert.That(untargeted.Verdict).IsEqualTo(FurionResidueVerdict.Inconclusive);
        var withoutEvidence = FurionResidueDumper.ClassifyNoLiveContexts("dump.dmp", null, "demo");
        await Assert.That(withoutEvidence.Verdict).IsEqualTo(FurionResidueVerdict.Inconclusive);
        var withFailedProbe = FurionResidueDumper.ClassifyNoLiveContexts("dump.dmp", failedProbe, "demo");
        await Assert.That(withFailedProbe.Verdict).IsEqualTo(FurionResidueVerdict.Inconclusive);
    }

    /// <summary>
    /// 验证卸载后详情 404
    /// </summary>
    [Test]
    public async Task Diagnose_PostUninstallDetail404_IsNotManagementGap()
    {
        const string residue = """[{"pluginId":"demo","status":"clean","staleBackup":false,"leaks":[],"probes":[]}]""";
        using var server = new DiagnoseManagementServer(path => path switch
        {
            "/plugins/residue" => (200, residue),
            "/plugins/pending-restarts" => (200, "[]"),
            "/plugins" => (200, "{\"items\":[]}"),
            "/plugins/demo" => (404, string.Empty),
            _ => (404, string.Empty)
        });

        var findings = await FurionResidueDumper.TryFetchManagementFindingsAsync(server.BaseUrl, null, "demo");

        await Assert.That(findings).IsEmpty();
        var (exitCode, output) = await RunProgramCapturingOutputAsync(
            ["diagnose", "--http-only", "--http", server.BaseUrl, "--plugin-id", "demo"]);
        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(output).DoesNotContain(FurionDiagnoseCodes.ManagementEndpointMissing);
    }

    /// <summary>
    /// 验证固定端点 404 的工具失败退出码
    /// </summary>
    [Test]
    public async Task Diagnose_ManagementEndpoints404_ExitInternalError()
    {
        using var server = FakeServer.Start(404, "{}");

        var (exitCode, _) = await RunProgramCapturingOutputAsync(
            ["diagnose", "--http-only", "--http", server.BaseUrl]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.InternalError);
    }

    /// <summary>
    /// 验证管理面告警保留转储
    /// </summary>
    [Test]
    public async Task Diagnose_DumpRetention_ConsidersWarningFindings()
    {
        var clean = new FurionResidueFinding(FurionResidueVerdict.Clean, "dump.dmp", 0);
        var cleanWithWarning = new FurionResidueFinding(
            FurionResidueVerdict.Clean,
            "dump.dmp",
            0,
            findings:
            [
                new FurionDiagnosticFinding(
                    FurionDiagnoseCodes.PendingRestart,
                    FurionDiagnosticSeverity.Warning,
                    "demo",
                    "still pending",
                    "restart")
            ]);
        var cleanWithInfo = new FurionResidueFinding(
            FurionResidueVerdict.Clean,
            "dump.dmp",
            0,
            findings:
            [
                new FurionDiagnosticFinding(
                    FurionDiagnoseCodes.PluginNotEnabled,
                    FurionDiagnosticSeverity.Info,
                    "demo",
                    "not enabled",
                    "enable")
            ]);
        var inconclusive = new FurionResidueFinding(FurionResidueVerdict.Inconclusive, "dump.dmp", 0);

        await Assert.That(DiagnoseCommand.ShouldRetainDump(clean, keepDump: false)).IsFalse();
        await Assert.That(DiagnoseCommand.ShouldRetainDump(clean, keepDump: true)).IsTrue();
        await Assert.That(DiagnoseCommand.ShouldRetainDump(cleanWithWarning, keepDump: false)).IsTrue();
        await Assert.That(DiagnoseCommand.ShouldRetainDump(cleanWithInfo, keepDump: false)).IsFalse();
        await Assert.That(DiagnoseCommand.ShouldRetainDump(inconclusive, keepDump: false)).IsTrue();
        await Assert.That(DiagnoseCommand.ResolveJsonOk(cleanWithWarning)).IsFalse();
    }

    /// <summary>
    /// 验证超时与定向无法定论的原因文本
    /// </summary>
    [Test]
    public async Task Diagnose_InconclusiveAndTimeoutText_UseActualReason()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        var dump = Path.Combine(Path.GetTempPath(), "furion-timeout-text-" + Guid.NewGuid().ToString("N") + ".dmp");
        await File.WriteAllBytesAsync(dump, [0x01]);
        var settings = CreateDiagnoseSettings(Path.GetTempPath(), explicitOutput: false);
        try
        {
            var timeoutOutput = CaptureOutput(() => InvokePrivate("WriteAnalysisTimeout", settings, dump, 0,
                Array.Empty<FurionDiagnosticFinding>(), null));
            await Assert.That(timeoutOutput).Contains("exceeded the 5 minute budget");
            await Assert.That(timeoutOutput).DoesNotContain("no target plugin id was given");
            await Assert.That(timeoutOutput).DoesNotContain("0 live plugin load context(s) were found");

            var targeted = new FurionResidueFinding(
                FurionResidueVerdict.Inconclusive,
                "dump.dmp",
                0,
                findings:
                [
                    new FurionDiagnosticFinding(
                        FurionDiagnoseCodes.Inconclusive,
                        FurionDiagnosticSeverity.Info,
                        "load-contexts",
                        "The dump contains no live load context of plugin 'demo'.",
                        "verify with a dump taken after activation and deactivation")
                ],
                failureReason: "The dump contains no live load context of plugin 'demo', but absence in one dump cannot prove the plugin was never loaded and unloaded; verify with a dump taken after activation and deactivation.");
            var targetedSettings = CreateDiagnoseSettings(Path.GetTempPath(), explicitOutput: false);
            typeof(DiagnoseCommand).GetNestedType("DiagnoseSettings", BindingFlags.NonPublic)!
                .GetProperty("PluginId")!.SetValue(targetedSettings, "demo");
            var targetedOutput = CaptureOutput(() => InvokePrivate("EmitReport", targetedSettings, 0, targeted, false));
            await Assert.That(targetedOutput).Contains("The dump contains no live load context of plugin 'demo'");
            await Assert.That(targetedOutput).DoesNotContain("no target plugin id was given");
            await Assert.That(targetedOutput).DoesNotContain("0 live plugin load context(s) were found");
        }
        finally
        {
            File.Delete(dump);
        }
    }

    /// <summary>
    /// 验证失败裁决保留管理面发现
    /// </summary>
    [Test]
    public async Task Diagnose_FailedVerdict_PreservesCollectedManagementFindings()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var finding = new FurionResidueFinding(
            FurionResidueVerdict.Failed,
            "dump.dmp",
            0,
            failureReason: "The dump contains no managed runtime.");
        FurionDiagnosticFinding[] findings =
        [
            new(FurionDiagnoseCodes.ManagementUnreachable, FurionDiagnosticSeverity.Warning, "management",
                "management endpoint unreachable", "pass --http")
        ];
        var originalError = Console.Error;
        using var writer = new StringWriter();
        Console.SetError(writer);
        int exitCode;
        try
        {
            var method = typeof(DiagnoseCommand).GetMethod("WriteFailedVerdict", BindingFlags.NonPublic | BindingFlags.Static)!;
            exitCode = (int)method.Invoke(null, [finding, null, findings, """[{"pluginId":"demo","status":"clean"}]"""])!;
        }
        finally
        {
            Console.SetError(originalError);
        }

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.InternalError);
        using var document = JsonDocument.Parse(writer.ToString().Trim());
        var error = document.RootElement.GetProperty("error");
        await Assert.That(error.GetProperty("code").GetString()).IsEqualTo(FurionDiagnoseCodes.NoRuntime);
        var details = error.GetProperty("details");
        await Assert.That(details.GetProperty("findings")[0].GetProperty("code").GetString())
            .IsEqualTo(FurionDiagnoseCodes.ManagementUnreachable);
        await Assert.That(details.GetProperty("managementReport").GetString())
            .IsEqualTo("""[{"pluginId":"demo","status":"clean"}]""");
    }

    /// <summary>
    /// 执行一个实际写出输出的动作并捕获标准输出
    /// </summary>
    /// <param name="action">要执行的动作</param>
    /// <returns>标准输出文本</returns>
    private static string CaptureOutput(Action action)
    {
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            action();
            return writer.ToString();
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    /// 按路径返回固定响应的诊断管理面替身
    /// </summary>
    private sealed class DiagnoseManagementServer : IDisposable
    {
        /// <summary>
        /// HTTP 监听器
        /// </summary>
        private readonly HttpListener _listener = new();

        /// <summary>
        /// 后台处理任务
        /// </summary>
        private readonly Task _serving;

        /// <summary>
        /// 停止信号
        /// </summary>
        private readonly CancellationTokenSource _cts = new();

        /// <summary>
        /// 路径到响应的映射
        /// </summary>
        private readonly Func<string, (int StatusCode, string Body)> _responder;

        /// <summary>
        /// 初始化并启动服务
        /// </summary>
        /// <param name="responder">路径到响应的映射</param>
        public DiagnoseManagementServer(Func<string, (int StatusCode, string Body)> responder)
        {
            _responder = responder;
            var port = GetFreePort();
            BaseUrl = $"http://127.0.0.1:{port}";
            _listener.Prefixes.Add(BaseUrl + "/");
            _listener.Start();
            _serving = Task.Run(ServeAsync);
        }

        /// <summary>
        /// 管理面基地址
        /// </summary>
        public string BaseUrl { get; }

        /// <summary>
        /// 处理请求
        /// </summary>
        private async Task ServeAsync()
        {
            while (!_cts.IsCancellationRequested && _listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return;
                }

                var path = context.Request.Url?.AbsolutePath ?? "/";
                var (statusCode, body) = _responder(path);
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.StatusCode = statusCode;
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                try
                {
                    await context.Response.OutputStream.WriteAsync(bytes);
                }
                catch (HttpListenerException)
                {
                }
                catch (ObjectDisposedException)
                {
                }

                context.Response.Close();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            _listener.Close();
            try
            {
                _serving.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
            }

            _cts.Dispose();
        }
    }
}
