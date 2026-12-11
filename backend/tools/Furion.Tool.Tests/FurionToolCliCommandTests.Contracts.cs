// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 命令行契约回归测试，覆盖签名材料错误码、清单字段错误码、诊断命令可终止性与默认输出名
/// </summary>
/// <remarks>
/// 三条契约都按冻结口径断言。
/// 失败断言必须能被单独复现，不依赖宿主或网络。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证非法 PEM 私钥返回签名材料错误退出码与冻结错误码
    /// </summary>
    /// <remarks>
    /// 退出码 4 表示签名材料错误，这类失败冻结为 <c>plugin.signing_key_invalid</c>。
    /// </remarks>
    [Test]
    public async Task Pack_InvalidPemFile_Exits4WithSigningKeyInvalid()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var keyDirectory = Directory.CreateTempSubdirectory("furion-pack-bad-pem-");
        var keyPath = Path.Combine(keyDirectory.FullName, "author-private.pem");
        await File.WriteAllTextAsync(keyPath, "this is not a pem file");
        var outputPath = Path.Combine(keyDirectory.FullName, "probe.fpkg");
        try
        {
            var (exitCode, output) = await RunPackAsync(
                staging.Source,
                outputPath,
                "-k",
                keyPath,
                "--signer",
                "Probe <probe@example.com>");

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.SignatureTrustError)
                .Because("an invalid PEM file is a signing-material error and must exit with code 4.");
            var failure = ParseFailure(output);
            await Assert.That(failure.Code).IsEqualTo("plugin.signing_key_invalid")
                .Because("this failure is frozen as plugin.signing_key_invalid.");
            await Assert.That(failure.Message).DoesNotContain("ArgumentException")
                .Because("tool output must not leak internal exception type names.");
            await Assert.That(string.IsNullOrWhiteSpace(failure.Remediation)).IsFalse()
                .Because("a registered failure code must carry an actionable remediation.");
        }
        finally
        {
            keyDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证清单字段取值错误报 invalid_manifest 且提示允许值
    /// </summary>
    /// <remarks>
    /// JSON 语法错误与字段校验错误分开，枚举写法错误属于后者。
    /// 修复前该输入被归为 plugin.package.invalid 并回显内部契约类型名。
    /// </remarks>
    [Test]
    public async Task Pack_InvalidEnumValue_ReportsInvalidManifestWithAllowedValues()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static manifest => manifest["shape"] = "in-process");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-invalid-shape-");
        var outputPath = Path.Combine(outputDirectory.FullName, "probe.fpkg");
        try
        {
            var (exitCode, output) = await RunPackAsync(staging.Source, outputPath);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.PackValidationError);
            var failure = ParseFailure(output);
            await Assert.That(failure.Code).IsEqualTo("plugin.package.invalid_manifest")
                .Because("a bad enum value is a manifest field error, not a package structure error.");
            await Assert.That(failure.Message).Contains("inProcess")
                .Because("the message must list the allowed shape values so the author can fix the manifest.");
            await Assert.That(failure.Message).DoesNotContain("Furion.Plugins.Manifest.")
                .Because("tool output must not leak internal contract type names.");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证诊断命令面对只接受连接不回包的端点时在上界内退出
    /// </summary>
    /// <remarks>
    /// 修复前首个管理面读取没有超时也没有接取消令牌，命令会无限挂起。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_SilentManagementEndpoint_ExitsWithinBound(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var accepted = new List<TcpClient>();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var acceptLoop = AcceptAndHoldAsync(listener, accepted, cancellationToken);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var baseUrl = string.Concat("http://", IPAddress.Loopback.ToString(), ":", port.ToString(), "/furion");
            var runTask = DiagnoseCommand.RunAsync(["--http-only", "--http", baseUrl]);
            var finished = await Task.WhenAny(runTask, Task.Delay(TimeSpan.FromSeconds(15)));
            stopwatch.Stop();
            await Assert.That(ReferenceEquals(finished, runTask)).IsTrue()
                .Because("diagnose must not hang when the management endpoint accepts but never answers.");
            await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(12))
                .Because("the management read must be bounded by its own timeout.");
            await Assert.That(await runTask).IsNotEqualTo(CliExitCodes.Success);
        }
        finally
        {
            listener.Stop();
            await acceptLoop;
            foreach (var client in accepted)
            {
                client.Dispose();
            }
        }
    }

    /// <summary>
    /// 验证默认输出名使用解析后的目录名
    /// </summary>
    /// <remarks>
    /// 修复前 -s . 会得到 ..fpkg，用户无法从文件名判断产物。
    /// </remarks>
    [Test]
    public async Task Pack_DefaultOutputName_UsesResolvedDirectoryName()
    {
        var workingDirectory = Directory.CreateTempSubdirectory("furion-pack-default-name-");
        try
        {
            var staging = Directory.CreateDirectory(Path.Combine(workingDirectory.FullName, "demo.staging"));
            var unresolved = staging.FullName + Path.DirectorySeparatorChar + "..";
            var resolved = PackCommand.ResolveDefaultOutputPath(unresolved);

            await Assert.That(Path.GetFileName(resolved)).IsEqualTo(workingDirectory.Name + ".fpkg");
            await Assert.That(Path.GetFileName(resolved)).IsNotEqualTo("..fpkg");
        }
        finally
        {
            workingDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 接受连接后保持不响应，模拟半开管理面
    /// </summary>
    /// <param name="listener">监听器</param>
    /// <param name="accepted">已接受的连接</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AcceptAndHoldAsync(TcpListener listener, List<TcpClient> accepted, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException or InvalidOperationException or OperationCanceledException)
            {
                return;
            }

            lock (accepted)
            {
                accepted.Add(client);
            }
        }
    }

    /// <summary>
    /// 验证不同作者密钥覆盖已签名包默认被拒、显式 --allow-resign 才放行
    /// </summary>
    [Test]
    public async Task Pack_ResignWithDifferentKeyWithoutFlag_IsRejected()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-resign-");
        var outputPath = Path.Combine(outputDirectory.FullName, "probe.fpkg");
        var keyPathA = Path.Combine(outputDirectory.FullName, "author-a.pem");
        var keyPathB = Path.Combine(outputDirectory.FullName, "author-b.pem");
        using var keyA = RSA.Create(2048);
        using var keyB = RSA.Create(2048);
        await File.WriteAllTextAsync(keyPathA, keyA.ExportPkcs8PrivateKeyPem());
        await File.WriteAllTextAsync(keyPathB, keyB.ExportPkcs8PrivateKeyPem());
        try
        {
            var firstExit = await PackCommand.RunAsync(["--source", staging.Source, "--output", outputPath,
                "--key-file", keyPathA, "--signer", "Author A <a@example.com>"]);
            await Assert.That(firstExit).IsEqualTo(CliExitCodes.Success);
            await Assert.That(File.Exists(outputPath)).IsTrue();

            var (exitCode, error) = await RunCapturingErrorAsync(() => PackCommand.RunAsync(["--source", staging.Source,
                "--output", outputPath, "--key-file", keyPathB, "--signer", "Author B <b@example.com>"]));
            await Assert.That(exitCode).IsEqualTo(CliExitCodes.IOError)
                .Because("replacing a signed package with a different author key must be rejected unless explicitly allowed");
            await Assert.That(error).Contains("--allow-resign");

            var resignExit = await PackCommand.RunAsync(["--source", staging.Source, "--output", outputPath,
                "--key-file", keyPathB, "--signer", "Author B <b@example.com>", "--allow-resign"]);
            await Assert.That(resignExit).IsEqualTo(CliExitCodes.Success)
                .Because("--allow-resign must permit an intentional author key replacement");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证无法定论且无 Warning 时按采集失败退出，诊断发现问题退出码不用于该情形
    /// </summary>
    [Test]
    public async Task Diagnose_InconclusiveWithoutWarnings_ExitsInternalError()
    {
        var finding = new FurionResidueFinding(
            FurionResidueVerdict.Inconclusive,
            findings:
            [
                new FurionDiagnosticFinding(
                    FurionDiagnoseCodes.Inconclusive,
                    FurionDiagnosticSeverity.Info,
                    "load-contexts",
                    "Live load contexts were found but could not be attributed.",
                    "Rerun with --plugin-id <id> right after unloading that plugin to get a residue verdict.")
            ],
            failureReason: "Live load contexts were found but could not be attributed.");
        var resolve = typeof(DiagnoseCommand).GetMethod("ResolveExitCode",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        var exitCode = (int)resolve.Invoke(null, [finding])!;

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.InternalError)
            .Because("an inconclusive diagnosis without warnings is a collection failure, not a residue finding");
    }

    /// <summary>
    /// 验证未签名包打包后提示 Strict 拒绝与签名命令
    /// </summary>
    [Test]
    public async Task Pack_Unsigned_RemindsStrictRejectionAndSigningCommand()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-unsigned-");
        var outputPath = Path.Combine(outputDirectory.FullName, "probe.fpkg");
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        int exitCode;
        try
        {
            exitCode = await PackCommand.RunAsync(["--source", staging.Source, "--output", outputPath]);
        }
        finally
        {
            Console.SetOut(originalOut);
            outputDirectory.Delete(recursive: true);
        }

        var output = writer.ToString();
        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(output).Contains("Strict")
            .Because("an unsigned package must warn that a Strict-trust host rejects it");
        await Assert.That(output).Contains("--key-file")
            .Because("the warning must name the signing switch instead of leaving the user stuck");
    }

    /// <summary>
    /// 验证诊断失败信封保留已采集的管理面发现
    /// </summary>
    [Test]
    public async Task Diagnose_FailureDetails_KeepCollectedManagementFindings()
    {
        FurionDiagnosticFinding[] findings =
        [
            new(FurionDiagnoseCodes.ManagementUnreachable, FurionDiagnosticSeverity.Warning, "management",
                "management endpoint unreachable", "pass --http")
        ];

        var details = DiagnoseCommand.BuildFindingsDetails(findings, """{"verdict":"Unknown"}""");

        await Assert.That(details).IsNotNull()
            .Because("a dump failure must not throw away management findings that were already collected");
        using var document = JsonDocument.Parse(details!.Value.GetRawText());
        await Assert.That(document.RootElement.GetProperty("findings")[0].GetProperty("code").GetString())
            .IsEqualTo(FurionDiagnoseCodes.ManagementUnreachable);
        await Assert.That(document.RootElement.GetProperty("managementReport").GetString())
            .IsEqualTo("""{"verdict":"Unknown"}""");
    }
}
