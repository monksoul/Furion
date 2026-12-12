// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 命令行参数契约回归测试，覆盖等号形式、终止符、互斥校验、JSON 失败信封与安静档输出
/// </summary>
/// <remarks>
/// 参数解析与输出档位属于冻结的 CLI 契约。
/// 每条断言都针对一个可单独复现的行为。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证 --name=value 形式与 --name value 等价
    /// </summary>
    [Test]
    public async Task CliParser_AcceptsEqualsForm()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-equals-");
        var outputPath = Path.Combine(outputDirectory.FullName, "probe.fpkg");
        try
        {
            var expanded = CliArguments.ExpandEqualsForm([$"--source={staging.Source}", $"--output={outputPath}"]);
            var exitCode = await PackCommand.RunAsync(expanded);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success)
                .Because("--name=value must be accepted exactly like --name value.");
            await Assert.That(File.Exists(outputPath)).IsTrue()
                .Because("the pack command must produce the requested output file.");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证 -- 之后的参数不再被当作全局选项剥离
    /// </summary>
    [Test]
    public async Task CliParser_HonorsDoubleDashTerminator()
    {
        var remaining = CliOutput.SplitGlobals(["--json", "pack", "--", "--verbosity", "quiet"], out var globals, out var error);

        await Assert.That(error).IsNull();
        await Assert.That(globals.Json).IsTrue();
        await Assert.That(globals.Verbosity).IsEqualTo(CliVerbosity.Normal)
            .Because("global options after -- must stay as literal arguments, not change the output mode.");
        await Assert.That(remaining).IsEquivalentTo(["pack", "--verbosity", "quiet"]);
    }

    /// <summary>
    /// 验证诊断目标参数互斥时按用法错误拒绝
    /// </summary>
    [Test]
    public async Task CliParser_RejectsConflictingDiagnoseTargets()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        var (exitCode, error) = await RunCapturingErrorAsync(() => DiagnoseCommand.RunAsync(["--dump", "missing.dmp", "--pid", "1"]));

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError)
            .Because("passing two diagnosis targets is a usage error, not a silent preference.");
        await Assert.That(error).Contains("only one of");
    }

    /// <summary>
    /// 验证 schema 参数错误在 JSON 模式下输出失败信封
    /// </summary>
    [Test]
    public async Task Schema_UsageError_EmitsJsonEnvelope()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var (exitCode, error) = await RunCapturingErrorAsync(() => PackCommand.RunSchemaAsync(["a", "b"]));

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError);
        var failure = ParseFailure(error);
        await Assert.That(failure.Code).IsEqualTo("cli.usage");
        await Assert.That(string.IsNullOrWhiteSpace(failure.Remediation)).IsFalse();
    }

    /// <summary>
    /// 验证安静档不再输出打包警告
    /// </summary>
    [Test]
    public async Task Pack_Quiet_SuppressesWarnings()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { }, extraFile: "probe.xml", extraContent: "<root />"u8.ToArray());
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-quiet-");
        try
        {
            var (exitCode, output) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, "probe.fpkg"));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(output).DoesNotContain("Warning:")
                .Because("quiet mode keeps the final result only and must not print warnings.");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证入口程序集没有 <c>IFurionPlugin</c> 时仍可打包
    /// </summary>
    [Test]
    public async Task Pack_EntryWithoutPluginType_Succeeds()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { }, stagingFolder: "http-client-plugin");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-module-only-");
        var outputPath = Path.Combine(outputDirectory.FullName, "probe.fpkg");
        try
        {
            var (exitCode, _) = await RunPackAsync(staging.Source, outputPath);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(File.Exists(outputPath)).IsTrue()
                .Because("the pack command must accept an entry assembly without an IFurionPlugin type.");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证签名缺少私钥时的修复建议使用命令行开关名
    /// </summary>
    [Test]
    public async Task Pack_SignerWithoutKey_RemediationUsesCliOptions()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-signer-");
        try
        {
            var (exitCode, output) = await RunPackAsync(
                staging.Source,
                Path.Combine(outputDirectory.FullName, "probe.fpkg"),
                "--signer",
                "Probe <probe@example.com>");

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.SignatureTrustError);
            var failure = ParseFailure(output);
            await Assert.That(failure.Code).IsEqualTo("plugin.signing_key_missing");
            await Assert.That(failure.Remediation).Contains("--key-file");
            await Assert.That(failure.Message).DoesNotContain("AuthorKeyPath")
                .Because("CLI users must see the command-line switch names, not library option names.");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证 JSON 信封是单行，失败码位于 error 字段
    /// </summary>
    [Test]
    public async Task JsonEnvelope_IsSingleLine()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Console.SetError(writer);
        try
        {
            CliOutput.WriteSuccess("probe", new { value = 1 });
            CliOutput.WriteFailure("probe", new CliFailure("cli.usage", "bad arguments", "retry"));
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }

        var lines = writer.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(2);
        foreach (var line in lines)
        {
            await Assert.That(line).DoesNotContain("\n");
            await Assert.That(line).StartsWith("{");
            await Assert.That(line).EndsWith("}");
        }

        await Assert.That(lines[0]).Contains("\"ok\":true");
        await Assert.That(lines[1]).Contains("\"error\"");
    }

    /// <summary>
    /// 验证 JSON 模式下警告写成结构化行而不是人类文本
    /// </summary>
    [Test]
    public async Task JsonMode_Warnings_AreStructuredNotHuman()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var originalError = Console.Error;
        using var writer = new StringWriter();
        Console.SetError(writer);
        try
        {
            CliOutput.WriteWarning("diagnose.management_timeout", "budget exhausted");
        }
        finally
        {
            Console.SetError(originalError);
            CliAmbient.Globals = CliGlobals.Default;
        }

        var line = writer.ToString().Trim();
        using var document = JsonDocument.Parse(line);
        await Assert.That(document.RootElement.GetProperty("warning").GetProperty("code").GetString()).IsEqualTo("diagnose.management_timeout");
        await Assert.That(line).DoesNotContain("warning:");
    }
}
