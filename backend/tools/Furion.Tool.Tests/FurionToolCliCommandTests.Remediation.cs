// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// CLI 失败信封的可粘贴修复动作测试
/// </summary>
/// <remarks>
/// --json 失败对象的 remediationCommand/remediationSnippet 必须给出可直接照做的命令或片段。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证缺签名私钥时失败信封带可粘贴命令
    /// </summary>
    [Test]
    public async Task Pack_SigningKeyMissingFailure_CarriesRemediationCommand()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-action-");
        var outputPath = Path.Combine(outputDirectory.FullName, "probe.fpkg");
        try
        {
            var (exitCode, error) = await RunCapturingErrorAsync(() => PackCommand.RunAsync(
                ["--source", staging.Source, "--output", outputPath, "--signer", "Author <a@example.com>"]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.SignatureTrustError);
            using var document = JsonDocument.Parse(error);
            var remediationCommand = document.RootElement.GetProperty("error").GetProperty("remediationCommand").GetString();
            await Assert.That(remediationCommand).Contains("--key-file");
            await Assert.That(document.RootElement.GetProperty("error").GetProperty("remediationSnippet").ValueKind)
                .IsEqualTo(JsonValueKind.Null);
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证缺清单时失败信封带可粘贴清单片段
    /// </summary>
    [Test]
    public async Task Pack_MissingManifestFailure_CarriesRemediationSnippet()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var sourceDirectory = Directory.CreateTempSubdirectory("furion-pack-empty-");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-empty-out-");
        var outputPath = Path.Combine(outputDirectory.FullName, "probe.fpkg");
        try
        {
            var (exitCode, error) = await RunCapturingErrorAsync(() => PackCommand.RunAsync(
                ["--source", sourceDirectory.FullName, "--output", outputPath]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.PackValidationError);
            using var document = JsonDocument.Parse(error);
            var snippet = document.RootElement.GetProperty("error").GetProperty("remediationSnippet").GetString();
            await Assert.That(snippet).Contains("plugin-id");
            await Assert.That(document.RootElement.GetProperty("error").GetProperty("remediationCommand").ValueKind)
                .IsEqualTo(JsonValueKind.Null);
        }
        finally
        {
            sourceDirectory.Delete(recursive: true);
            outputDirectory.Delete(recursive: true);
        }
    }
}
