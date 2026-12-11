// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;

namespace Furion.Tool.Tests;

/// <summary>
/// 诊断预算降级、输出目录与超时提示的测试
/// </summary>
/// <remarks>
/// 管理面超时不得中止显式转储分析，干净结果不得删除用户目录，超时必须提示保留与清理。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证管理面预算超时后仍继续分析显式转储
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task SlowManagementEndpoint_StillAnalyzesExplicitDump(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var server = new SlowManagementServer();
        var directory = Directory.CreateTempSubdirectory("furion-diagnose-slow-");
        var dump = Path.Combine(directory.FullName, "probe.dmp");
        await File.WriteAllBytesAsync(dump, "not a dump"u8.ToArray());
        try
        {
            var (exitCode, error) = await RunCapturingErrorAsync(
                () => DiagnoseCommand.RunAsync(["--dump", dump, "--http", server.BaseUrl]));

            await Assert.That(exitCode).IsNotEqualTo(CliExitCodes.Success);
            var jsonLine = error.TrimEnd('\r', '\n').Split('\n', StringSplitOptions.RemoveEmptyEntries).Last();
            var failure = ParseFailure(jsonLine);
            await Assert.That(failure.Code).IsNotEqualTo(FurionDiagnoseCodes.ManagementUnreachable)
                .Because("a management timeout must degrade to dump analysis instead of aborting the explicit dump.");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证显式输出目录在干净结果后保留，自建目录才删除
    /// </summary>
    [Test]
    public async Task CleanRunWithExplicitOutputDirectory_KeepsDirectory()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        var explicitDirectory = Directory.CreateTempSubdirectory("furion-diagnose-explicit-");
        var implicitDirectory = Directory.CreateTempSubdirectory("furion-diagnose-implicit-");
        try
        {
            var explicitDump = Path.Combine(explicitDirectory.FullName, "clean.dmp");
            await File.WriteAllBytesAsync(explicitDump, [0x01]);
            var explicitSettings = CreateDiagnoseSettings(explicitDirectory.FullName, explicitOutput: true);
            InvokePrivate("ReleaseCollectedDump", explicitSettings, explicitDump, true);
            await Assert.That(File.Exists(explicitDump)).IsFalse();
            await Assert.That(Directory.Exists(explicitDirectory.FullName)).IsTrue()
                .Because("an explicit --output directory belongs to the caller and must not be removed.");

            var implicitDump = Path.Combine(implicitDirectory.FullName, "clean.dmp");
            await File.WriteAllBytesAsync(implicitDump, [0x01]);
            var implicitSettings = CreateDiagnoseSettings(implicitDirectory.FullName, explicitOutput: false);
            InvokePrivate("ReleaseCollectedDump", implicitSettings, implicitDump, true);
            await Assert.That(File.Exists(implicitDump)).IsFalse();
            await Assert.That(Directory.Exists(implicitDirectory.FullName)).IsFalse()
                .Because("a self-created empty output directory is removed after a clean run.");
        }
        finally
        {
            if (Directory.Exists(explicitDirectory.FullName))
            {
                explicitDirectory.Delete(recursive: true);
            }

            if (Directory.Exists(implicitDirectory.FullName))
            {
                implicitDirectory.Delete(recursive: true);
            }
        }
    }

    /// <summary>
    /// 验证分析超时提示保留转储、敏感数据警告与清理命令
    /// </summary>
    [Test]
    public async Task AnalysisTimeout_ReportsRetainedDumpAndCleanup()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        var directory = Directory.CreateTempSubdirectory("furion-diagnose-timeout-");
        var dump = Path.Combine(directory.FullName, "timeout.dmp");
        await File.WriteAllBytesAsync(dump, [0x01]);
        try
        {
            var settings = CreateDiagnoseSettings(directory.FullName, explicitOutput: false);
            var original = Console.Out;
            using var writer = new StringWriter();
            Console.SetOut(writer);
            try
            {
                InvokePrivate("WriteAnalysisTimeout", settings, dump, 0, Array.Empty<FurionDiagnosticFinding>(), null);
            }
            finally
            {
                Console.SetOut(original);
            }

            var text = writer.ToString();
            await Assert.That(text).Contains("dump retained:");
            await Assert.That(text).Contains("warning:");
            await Assert.That(text).Contains("cleanup:");
            await Assert.That(File.Exists(dump)).IsTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证管理面残留对象的 leaks/unknown/staleBackup 分类被解析
    /// </summary>
    [Test]
    public async Task ManagementResidueCategories_AreParsed()
    {
        const string body = "{\"leaks\":[\"leak-demo\"],\"unknown\":[{\"pluginId\":\"unknown-demo\"}],\"staleBackup\":[\"backup-demo\"]}";
        using var server = FakeServer.Start(200, body);
        var findings = await FurionResidueDumper.TryFetchManagementFindingsAsync(server.BaseUrl, null, null);

        await Assert.That(findings.Any(static finding => finding.Code == FurionDiagnoseCodes.ResidueLeakSuspected && finding.Target == "leak-demo")).IsTrue();
        await Assert.That(findings.Any(static finding => finding.Code == FurionDiagnoseCodes.Inconclusive && finding.Target == "unknown-demo")).IsTrue();
        await Assert.That(findings.Any(static finding => finding.Code == FurionDiagnoseCodes.PendingRestart && finding.Target == "backup-demo")).IsTrue();
    }

    /// <summary>
    /// 通过反射构造诊断设置
    /// </summary>
    /// <param name="outputDirectory">输出目录</param>
    /// <param name="explicitOutput">是否显式指定输出目录</param>
    /// <returns>诊断设置实例</returns>
    private static object CreateDiagnoseSettings(string outputDirectory, bool explicitOutput)
    {
        var type = typeof(DiagnoseCommand).GetNestedType("DiagnoseSettings", BindingFlags.NonPublic)!;
        var settings = Activator.CreateInstance(type)!;
        type.GetProperty("OutputDir")!.SetValue(settings, outputDirectory);
        type.GetProperty("OutputDirectoryExplicit")!.SetValue(settings, explicitOutput);
        return settings;
    }

    /// <summary>
    /// 调用诊断命令的私有静态方法
    /// </summary>
    /// <param name="name">方法名</param>
    /// <param name="arguments">参数</param>
    private static void InvokePrivate(string name, params object?[] arguments)
    {
        var method = typeof(DiagnoseCommand).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;
        _ = method.Invoke(null, arguments);
    }

    /// <summary>
    /// 延迟响应的本地管理面
    /// </summary>
    private sealed class SlowManagementServer : IDisposable
    {
        /// <summary>
        /// HTTP 监听器
        /// </summary>
        private readonly HttpListener _listener = new();

        /// <summary>
        /// 响应延迟
        /// </summary>
        private readonly TimeSpan _delay = TimeSpan.FromSeconds(12);

        /// <summary>
        /// 后台处理任务
        /// </summary>
        private readonly Task _task;

        /// <summary>
        /// 初始化并启动服务
        /// </summary>
        public SlowManagementServer()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            BaseUrl = $"http://127.0.0.1:{port}";
            _listener.Prefixes.Add(BaseUrl + "/");
            _listener.Start();
            _task = Task.Run(ServeAsync);
        }

        /// <summary>
        /// 管理面基地址
        /// </summary>
        public string BaseUrl { get; }

        /// <summary>
        /// 处理请求并延迟响应
        /// </summary>
        private async Task ServeAsync()
        {
            while (_listener.IsListening)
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

                await Task.Delay(_delay);
                context.Response.StatusCode = 200;
                context.Response.ContentType = "application/json";
                var payload = Encoding.UTF8.GetBytes("[]");
                context.Response.ContentLength64 = payload.Length;
                await context.Response.OutputStream.WriteAsync(payload);
                context.Response.Close();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _listener.Stop();
            _listener.Close();
            try
            {
                _task.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
            }
        }
    }
}
